import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import {
  attachmentLimitBytes,
  chatApi,
  MAX_ATTACHMENT_BYTES,
  MAX_MESSAGE_LENGTH,
  newClientMessageId,
  resolveMessageQuery,
  toAttachmentApiPath,
  validateAttachmentFile,
  type ChatMessageResponse,
  type ChatMessageType,
} from './chatApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => {
  vi.clearAllMocks();
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('MAX_MESSAGE_LENGTH', () => {
  it('is 4000 — the server limit (contract §5.4 rule 6)', () => {
    expect(MAX_MESSAGE_LENGTH).toBe(4000);
  });
});

describe('newClientMessageId', () => {
  const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;

  it('is a GUID (the server binds SendChatMessageRequest.Id as Guid?), new each time', () => {
    const a = newClientMessageId();
    expect(a).toMatch(GUID);
    expect(newClientMessageId()).not.toBe(a);
  });

  it('is still a GUID without crypto.randomUUID', () => {
    vi.stubGlobal('crypto', { getRandomValues: (b: Uint8Array) => b.fill(7) });
    expect(newClientMessageId()).toMatch(GUID);
  });
});

describe('resolveMessageQuery', () => {
  it('defaults to page 1, size 50', () => {
    expect(resolveMessageQuery()).toEqual({ pageNumber: 1, pageSize: 50 });
  });

  it('clamps pageSize to 1–50 and pageNumber to >= 1', () => {
    expect(resolveMessageQuery({ pageNumber: 0, pageSize: 500 }).pageNumber).toBe(1);
    expect(resolveMessageQuery({ pageNumber: 0, pageSize: 500 }).pageSize).toBe(50);
    expect(resolveMessageQuery({ pageNumber: -3, pageSize: 0 }).pageSize).toBe(1);
  });
});

describe('chatApi', () => {
  it('passes the new ChatMessageType values through (ImageAttachment -> Image, LabReportPdf -> File)', async () => {
    // The new backend's ChatMessageType is Text | Image | File |
    // SystemNotice. The old values ImageAttachment / LabReportPdf no
    // longer exist — a message of each new type must flow through
    // unchanged.
    const types: ChatMessageType[] = ['Text', 'Image', 'File', 'SystemNotice', 'Video', 'VoiceNote'];
    const messages: ChatMessageResponse[] = types.map((messageType, i) => ({
      id: `m${i}`,
      chatRoomId: 'room-1',
      senderUserId: 'user-1',
      senderRole: 'Pharmacist',
      messageType,
      messageContent: 'x',
      attachmentUrl: null,
      isRead: false,
      sentAtUtc: '2026-11-30T10:00:00Z',
    }));
    mockApiFetch.mockResolvedValue({
      items: messages,
      totalCount: 6,
      pageNumber: 1,
      pageSize: 50,
      totalPages: 1,
    });
    const page = await chatApi.listMessages('c1');
    expect(page.items?.map((m) => m.messageType)).toEqual(['Text', 'Image', 'File', 'SystemNotice', 'Video', 'VoiceNote']);
  });

  it('listMessages sends ONLY pageNumber + pageSize', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await chatApi.listMessages('c1', { pageNumber: 3 });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/messages', {
      query: { pageNumber: 3, pageSize: 50 },
    });
  });

  it('listMessages clamps pageSize to 50 before sending', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await chatApi.listMessages('c1', { pageSize: 999 });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/messages', {
      query: { pageNumber: 1, pageSize: 50 },
    });
  });

  it('history asks for the newest page by limit only, then pages back with before', async () => {
    mockApiFetch.mockResolvedValue({ items: [], hasMore: false, nextBefore: null });
    await chatApi.history('c1');
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultations/c1/messages/history', { query: { limit: 50 } });

    await chatApi.history('c1', { before: 'm-10', limit: 20 });
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultations/c1/messages/history', {
      query: { before: 'm-10', limit: 20 },
    });
  });

  it('history clamps limit to the server range 1–100', async () => {
    mockApiFetch.mockResolvedValue({ items: [], hasMore: false, nextBefore: null });
    await chatApi.history('c1', { limit: 500 });
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultations/c1/messages/history', { query: { limit: 100 } });
    await chatApi.history('c1', { limit: 0 });
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultations/c1/messages/history', { query: { limit: 1 } });
  });

  it('sendMessage POSTs SendChatMessageRequest to /messages', async () => {
    mockApiFetch.mockResolvedValue({ id: 'm9' });
    await chatApi.sendMessage('c1', { messageContent: 'hello', messageType: 'Text' });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/messages', {
      method: 'POST',
      body: { messageContent: 'hello', attachmentFileId: null, messageType: 'Text' },
    });
  });

  it('sendMessage with a client id sends it as the message id and as the Idempotency-Key', async () => {
    mockApiFetch.mockResolvedValue({ id: 'id-1' });
    await chatApi.sendMessage('c1', { messageContent: 'hello', messageType: 'Text', id: 'id-1' });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/messages', {
      method: 'POST',
      body: { messageContent: 'hello', attachmentFileId: null, messageType: 'Text', id: 'id-1' },
      idempotencyKey: 'id-1',
    });
  });

  it('markDelivered / markRead POST the receipt with an optional upToMessageId', async () => {
    mockApiFetch.mockResolvedValue({ chatRoomId: 'room-1', markedCount: 2, atUtc: '2026-12-01T10:00:00Z' });
    await chatApi.markDelivered('c1');
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultations/c1/messages/delivered', {
      method: 'POST',
      body: { upToMessageId: null },
    });
    await chatApi.markRead('c1', 'm5');
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultations/c1/messages/read', {
      method: 'POST',
      body: { upToMessageId: 'm5' },
    });
  });

  it('uploadAttachment runs the ticket flow: request, PUT to the signed URL, confirm', async () => {
    const ticket = {
      attachmentUrl: '/api/v1/consultations/c1/attachments/f1',
      upload: {
        fileId: 'f1',
        uploadUrl: 'https://storage.test/upload/f1?sig=x',
        uploadMethod: 'PUT',
        uploadHeaders: { 'Content-Type': 'image/png' },
        uploadExpiresAtUtc: '2026-12-01T10:05:00Z',
        maxSizeBytes: 10 * 1024 * 1024,
        file: {},
      },
    };
    mockApiFetch.mockImplementation((path: string) =>
      Promise.resolve(path.endsWith('/confirm') ? { attachmentUrl: ticket.attachmentUrl, file: {}, links: null } : ticket),
    );
    const fetchMock = vi.fn(async () => new Response(null, { status: 200 }));
    vi.stubGlobal('fetch', fetchMock);

    const file = new File(['bytes'], 'lab.png', { type: 'image/png' });
    const uploaded = await chatApi.uploadAttachment('c1', file);

    expect(mockApiFetch).toHaveBeenNthCalledWith(1, '/consultations/c1/attachments/uploads', {
      method: 'POST',
      body: { fileName: 'lab.png', contentType: 'image/png', sizeBytes: file.size },
    });
    expect(fetchMock).toHaveBeenCalledWith('https://storage.test/upload/f1?sig=x', {
      method: 'PUT',
      headers: { 'Content-Type': 'image/png' },
      body: file,
    });
    expect(mockApiFetch).toHaveBeenNthCalledWith(2, '/consultations/c1/attachments/f1/confirm', { method: 'POST' });
    expect(uploaded).toEqual({
      attachmentUrl: '/api/v1/consultations/c1/attachments/f1',
      fileId: 'f1',
      fileName: 'lab.png',
      contentType: 'image/png',
      sizeBytes: file.size,
    });
  });
});

describe('validateAttachmentFile', () => {
  const png = (size: number, name = 'photo.png') =>
    new File([new ArrayBuffer(size)], name, { type: 'image/png' });

  const pdf = (size: number) => new File([new ArrayBuffer(size)], 'report.pdf', { type: 'application/pdf' });
  const MB = 1024 * 1024;

  it('accepts JPEG/PNG/WEBP images up to 10 MB and PDFs up to 15 MB (MediaOptions defaults)', () => {
    expect(validateAttachmentFile(png(100))).toBe('ok');
    expect(validateAttachmentFile(new File(['x'], 'a.jpg', { type: 'image/jpeg' }))).toBe('ok');
    expect(validateAttachmentFile(new File(['x'], 'a.webp', { type: 'image/webp' }))).toBe('ok');
    expect(validateAttachmentFile(new File(['x'], 'a.pdf', { type: 'application/pdf' }))).toBe('ok');
    expect(validateAttachmentFile(png(10 * MB))).toBe('ok');
    expect(validateAttachmentFile(pdf(MAX_ATTACHMENT_BYTES))).toBe('ok');
  });

  it('rejects oversize files per type', () => {
    expect(validateAttachmentFile(png(10 * MB + 1))).toBe('tooLarge');
    expect(validateAttachmentFile(pdf(MAX_ATTACHMENT_BYTES + 1))).toBe('tooLarge');
    expect(attachmentLimitBytes('image/png')).toBe(10 * MB);
    expect(attachmentLimitBytes('application/pdf')).toBe(15 * MB);
    expect(attachmentLimitBytes('text/plain')).toBeNull();
  });

  it('rejects unsupported types and mismatched extensions', () => {
    expect(validateAttachmentFile(new File(['x'], 'a.txt', { type: 'text/plain' }))).toBe('badType');
    expect(validateAttachmentFile(new File(['x'], 'a.pdf', { type: 'image/png' }))).toBe('badType');
    expect(validateAttachmentFile(new File(['x'], 'a.png', { type: 'application/pdf' }))).toBe('badType');
  });
});

describe('toAttachmentApiPath', () => {
  it('strips the /api/v1 prefix the backend reference carries', () => {
    expect(toAttachmentApiPath('/api/v1/consultations/c1/attachments/f1')).toBe('/consultations/c1/attachments/f1');
  });

  it('strips the /api prefix from the backend attachment path', () => {
    expect(toAttachmentApiPath('/api/consultations/c1/attachments/stored.png')).toBe(
      '/consultations/c1/attachments/stored.png',
    );
  });

  it('reduces an absolute URL to its pathname, minus the /api prefix', () => {
    expect(toAttachmentApiPath('https://example.com/api/consultations/c1/attachments/f.pdf')).toBe(
      '/consultations/c1/attachments/f.pdf',
    );
  });

  it('leaves an already-relative path unchanged', () => {
    expect(toAttachmentApiPath('/consultations/c1/attachments/f.pdf')).toBe(
      '/consultations/c1/attachments/f.pdf',
    );
  });
});

describe('downloadAttachment', () => {
  it('reads the signed link through the authenticated client, then fetches the bytes from it', async () => {
    const blob = new Blob(['bytes'], { type: 'image/png' });
    mockApiFetch.mockResolvedValue({
      attachmentUrl: '/api/v1/consultations/c1/attachments/f1',
      file: { status: 'Ready' },
      links: { url: 'https://storage.test/f1?sig=x', thumbnailUrl: null, previewUrl: null, expiresAtUtc: '2026-12-01T10:05:00Z' },
    });
    const fetchMock = vi.fn(async () => new Response(blob, { status: 200 }));
    vi.stubGlobal('fetch', fetchMock);

    const result = await chatApi.downloadAttachment('/api/v1/consultations/c1/attachments/f1');
    expect(result).toBeInstanceOf(Blob);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/attachments/f1');
    // The signed link is the authorization — no Authorization header.
    expect(fetchMock).toHaveBeenCalledWith('https://storage.test/f1?sig=x');
  });

  it('a file that is not Ready yet (no links) fails with ATTACHMENT_NOT_READY', async () => {
    mockApiFetch.mockResolvedValue({ attachmentUrl: '/api/v1/consultations/c1/attachments/f1', file: { status: 'Processing' }, links: null });
    await expect(chatApi.downloadAttachment('/api/v1/consultations/c1/attachments/f1')).rejects.toMatchObject({
      status: 409,
      code: 'ATTACHMENT_NOT_READY',
    });
  });
});
