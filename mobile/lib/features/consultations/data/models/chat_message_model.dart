import 'package:healthcare_app/features/consultations/domain/entities/chat_message_entity.dart';

/// Parses both the REST response and the SignalR payload. The key lookup
/// ignores letter case, so it works whichever casing the server uses.
class ChatMessageModel extends ChatMessageEntity {
  const ChatMessageModel({
    required super.id,
    required super.chatRoomId,
    required super.senderRole,
    required super.messageType,
    required super.messageContent,
    required super.sentAtUtc,
    super.attachmentUrl,
  });

  factory ChatMessageModel.fromJson(Map<dynamic, dynamic> json) {
    final map = <String, Object?>{
      for (final entry in json.entries)
        entry.key.toString().toLowerCase(): entry.value,
    };
    final sentAt = map['sentatutc'];
    return ChatMessageModel(
      id: map['id']?.toString() ?? '',
      chatRoomId: map['chatroomid']?.toString() ?? '',
      senderRole: map['senderrole']?.toString() ?? '',
      messageType: map['messagetype']?.toString() ?? 'Text',
      messageContent: map['messagecontent']?.toString() ?? '',
      sentAtUtc: sentAt is String ? DateTime.tryParse(sentAt) : null,
      attachmentUrl: map['attachmenturl']?.toString(),
    );
  }
}
