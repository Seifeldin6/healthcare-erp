import 'package:healthcare_app/features/consultations/domain/entities/chat_message_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/chat_realtime_client.dart';

enum ChatView { loading, ready, failure }

enum ChatImageError { tooLarge, uploadFailed }

class ChatState {
  final ChatView view;

  /// Oldest first.
  final List<ChatMessageEntity> messages;
  final ChatConnectionStatus connection;
  final bool isReadOnly;
  final String? errorMessage;

  /// Goes up by one every time a message could not be sent.
  final int sendErrorCount;

  /// True while a photo is being uploaded.
  final bool isUploading;

  /// Set when the last photo could not be sent (shown once as a message).
  final ChatImageError? imageError;
  final int imageErrorCount;

  const ChatState({
    this.view = ChatView.loading,
    this.messages = const [],
    this.connection = ChatConnectionStatus.connecting,
    this.isReadOnly = false,
    this.errorMessage,
    this.sendErrorCount = 0,
    this.isUploading = false,
    this.imageError,
    this.imageErrorCount = 0,
  });

  ChatState copyWith({
    ChatView? view,
    List<ChatMessageEntity>? messages,
    ChatConnectionStatus? connection,
    bool? isReadOnly,
    String? errorMessage,
    int? sendErrorCount,
    bool? isUploading,
    ChatImageError? imageError,
    int? imageErrorCount,
  }) {
    return ChatState(
      view: view ?? this.view,
      messages: messages ?? this.messages,
      connection: connection ?? this.connection,
      isReadOnly: isReadOnly ?? this.isReadOnly,
      errorMessage: errorMessage ?? this.errorMessage,
      sendErrorCount: sendErrorCount ?? this.sendErrorCount,
      isUploading: isUploading ?? this.isUploading,
      imageError: imageError ?? this.imageError,
      imageErrorCount: imageErrorCount ?? this.imageErrorCount,
    );
  }
}
