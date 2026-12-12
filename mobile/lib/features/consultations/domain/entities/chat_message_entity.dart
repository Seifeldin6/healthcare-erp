class ChatMessageEntity {
  final String id;
  final String chatRoomId;

  /// Patient, Pharmacist or System.
  final String senderRole;
  final String messageType;
  final String messageContent;
  final DateTime? sentAtUtc;

  /// Set for image / file messages (a path or a full URL).
  final String? attachmentUrl;

  const ChatMessageEntity({
    required this.id,
    required this.chatRoomId,
    required this.senderRole,
    required this.messageType,
    required this.messageContent,
    required this.sentAtUtc,
    this.attachmentUrl,
  });

  /// This is the patient app, so a message from the patient is "mine".
  bool get isFromPatient => senderRole.toLowerCase() == 'patient';

  bool get isImage =>
      messageType.toLowerCase() == 'image' &&
      (attachmentUrl?.isNotEmpty ?? false);

  bool get isSystem => senderRole.toLowerCase() == 'system';
}
