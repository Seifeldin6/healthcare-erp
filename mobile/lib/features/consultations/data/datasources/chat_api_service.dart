import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:healthcare_app/core/networking/api_constants.dart';
import 'package:healthcare_app/features/consultations/data/models/chat_message_model.dart';

class ChatMessagesPage {
  final List<ChatMessageModel> items;
  final int totalPages;

  const ChatMessagesPage({required this.items, required this.totalPages});
}

class ChatApiService {
  final Dio _dio;

  ChatApiService(this._dio);

  /// GET /api/consultations/{id}/messages (oldest first)
  Future<ChatMessagesPage> getMessages({
    required String consultationId,
    required int pageNumber,
    required int pageSize,
  }) async {
    final response = await _dio.get<dynamic>(
      '${ApiConstants.baseUrl}${ApiConstants.consultations}/$consultationId/messages',
      queryParameters: <String, dynamic>{
        'pageNumber': pageNumber,
        'pageSize': pageSize,
      },
    );
    final json = Map<String, dynamic>.from(response.data as Map);
    final rawItems = json['items'];
    final items = rawItems is List
        ? rawItems.whereType<Map>().map(ChatMessageModel.fromJson).toList()
        : <ChatMessageModel>[];
    return ChatMessagesPage(
      items: items,
      totalPages: (json['totalPages'] as num?)?.toInt() ?? 1,
    );
  }

  /// POST /api/consultations/{id}/attachments (multipart field `file`).
  /// Returns the `attachmentUrl` of the stored file.
  Future<String> uploadAttachment({
    required String consultationId,
    required Uint8List bytes,
    required String fileName,
  }) async {
    final form = FormData.fromMap(<String, dynamic>{
      'file': MultipartFile.fromBytes(
        bytes,
        filename: fileName,
        contentType: DioMediaType.parse(_contentTypeFor(fileName)),
      ),
    });
    final response = await _dio.post<dynamic>(
      '${ApiConstants.baseUrl}${ApiConstants.consultations}/$consultationId/attachments',
      data: form,
      options: Options(contentType: 'multipart/form-data'),
    );
    final json = Map<String, dynamic>.from(response.data as Map);
    final url = json['attachmentUrl']?.toString() ?? '';
    if (url.isEmpty) {
      throw const FormatException('Missing attachmentUrl in the response');
    }
    return url;
  }

  /// GET on the attachment path. The file is protected, so it goes through
  /// Dio (which carries the login token) and not through a plain image URL.
  Future<Uint8List> downloadAttachment(String attachmentUrl) async {
    final url = attachmentUrl.startsWith('http')
        ? attachmentUrl
        : '${ApiConstants.baseUrl}${attachmentUrl.startsWith('/') ? '' : '/'}$attachmentUrl';
    final response = await _dio.get<List<int>>(
      url,
      options: Options(responseType: ResponseType.bytes),
    );
    return Uint8List.fromList(response.data ?? const <int>[]);
  }

  static String _contentTypeFor(String fileName) {
    final name = fileName.toLowerCase();
    if (name.endsWith('.png')) return 'image/png';
    if (name.endsWith('.webp')) return 'image/webp';
    return 'image/jpeg';
  }
}
