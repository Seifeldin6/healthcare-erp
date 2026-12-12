import 'package:healthcare_app/features/consultations/domain/entities/chat_message_entity.dart';

enum ChatConnectionStatus { connecting, connected, disconnected }

/// Live connection to the consultation chat room.
abstract class ChatRealtimeClient {
  Stream<ChatMessageEntity> get messages;

  Stream<ChatConnectionStatus> get status;

  /// Opens the connection and joins the room. Throws when it fails.
  Future<void> connect(String chatRoomId);

  /// Throws when the message could not be sent.
  Future<void> sendMessage({
    required String chatRoomId,
    required String text,
    String messageType = 'Text',
    String? attachmentUrl,
  });

  Future<void> disconnect();

  Future<void> dispose();
}
