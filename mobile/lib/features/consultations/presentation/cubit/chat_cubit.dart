import 'dart:async';
import 'dart:typed_data';

import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/entities/chat_message_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/chat_realtime_client.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/get_chat_messages_use_case.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/send_chat_image_use_case.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/chat_state.dart';

class ChatCubit extends Cubit<ChatState> {
  final GetChatMessagesUseCase _getMessages;
  final SendChatImageUseCase _sendImage;
  final ChatRealtimeClient _realtime;

  ChatCubit(this._getMessages, this._sendImage, this._realtime)
    : super(const ChatState());

  /// The server accepts photos up to 5 MB.
  static const int maxImageBytes = 5 * 1024 * 1024;

  static const Duration _reconnectDelay = Duration(seconds: 3);

  String _consultationId = '';
  String _chatRoomId = '';
  StreamSubscription<ChatMessageEntity>? _messageSubscription;
  StreamSubscription<ChatConnectionStatus>? _statusSubscription;
  Timer? _reconnectTimer;
  bool _hasConnectedBefore = false;

  Future<void> start({
    required String consultationId,
    required String chatRoomId,
    required bool isReadOnly,
  }) async {
    _consultationId = consultationId;
    _chatRoomId = chatRoomId;
    emit(ChatState(isReadOnly: isReadOnly));

    final result = await _getMessages(consultationId);
    if (isClosed) return;

    switch (result) {
      case Success(:final data):
        emit(state.copyWith(view: ChatView.ready, messages: data));
      case Failure(:final errorHandler):
        emit(
          state.copyWith(
            view: ChatView.failure,
            errorMessage: errorHandler.message,
          ),
        );
        return;
    }

    // A finished consultation is only read, so there is nothing to connect.
    if (isReadOnly) return;

    _messageSubscription = _realtime.messages.listen(_onMessage);
    _statusSubscription = _realtime.status.listen(_onStatus);
    await _connect();
  }

  Future<void> retry() {
    return start(
      consultationId: _consultationId,
      chatRoomId: _chatRoomId,
      isReadOnly: state.isReadOnly,
    );
  }

  Future<void> _connect() async {
    if (isClosed) return;
    try {
      await _realtime.connect(_chatRoomId);
    } catch (_) {
      // The client reports "disconnected", which schedules the next attempt.
    }
  }

  void _onStatus(ChatConnectionStatus status) {
    if (isClosed) return;
    emit(state.copyWith(connection: status));

    if (status == ChatConnectionStatus.connected) {
      _reconnectTimer?.cancel();
      // After a reconnect, fetch what arrived while we were offline.
      if (_hasConnectedBefore) unawaited(_refreshMessages());
      _hasConnectedBefore = true;
    } else if (status == ChatConnectionStatus.disconnected) {
      _scheduleReconnect();
    }
  }

  void _scheduleReconnect() {
    if (isClosed || (_reconnectTimer?.isActive ?? false)) return;
    _reconnectTimer = Timer(_reconnectDelay, _connect);
  }

  Future<void> _refreshMessages() async {
    final result = await _getMessages(_consultationId);
    if (isClosed) return;
    if (result case Success(:final data)) {
      final known = state.messages.map((m) => m.id).toSet();
      final missing = data.where((m) => !known.contains(m.id)).toList();
      if (missing.isNotEmpty) {
        emit(
          state.copyWith(messages: _sorted([...state.messages, ...missing])),
        );
      }
    }
  }

  void _onMessage(ChatMessageEntity message) {
    if (isClosed) return;
    if (message.chatRoomId.toLowerCase() != _chatRoomId.toLowerCase()) return;
    if (state.messages.any((m) => m.id == message.id)) return;
    emit(state.copyWith(messages: [...state.messages, message]));
  }

  List<ChatMessageEntity> _sorted(List<ChatMessageEntity> list) {
    final copy = [...list];
    copy.sort((a, b) {
      final left = a.sentAtUtc ?? DateTime.fromMillisecondsSinceEpoch(0);
      final right = b.sentAtUtc ?? DateTime.fromMillisecondsSinceEpoch(0);
      return left.compareTo(right);
    });
    return copy;
  }

  /// The server sends the message back to everyone in the room (including
  /// us), so it shows up through [_onMessage].
  Future<void> send(String text) async {
    final content = text.trim();
    if (content.isEmpty) return;

    if (state.connection != ChatConnectionStatus.connected) {
      emit(state.copyWith(sendErrorCount: state.sendErrorCount + 1));
      return;
    }

    try {
      await _realtime.sendMessage(chatRoomId: _chatRoomId, text: content);
    } catch (_) {
      if (!isClosed) {
        emit(state.copyWith(sendErrorCount: state.sendErrorCount + 1));
      }
    }
  }

  /// Uploads a photo, then sends an Image message that points at it. The
  /// server sends the message back through [_onMessage].
  Future<void> sendImage({
    required Uint8List bytes,
    required String fileName,
  }) async {
    if (state.isUploading) return;

    if (bytes.lengthInBytes > maxImageBytes) {
      _emitImageError(ChatImageError.tooLarge);
      return;
    }
    if (state.connection != ChatConnectionStatus.connected) {
      emit(state.copyWith(sendErrorCount: state.sendErrorCount + 1));
      return;
    }

    emit(state.copyWith(isUploading: true));
    final result = await _sendImage(
      consultationId: _consultationId,
      bytes: bytes,
      fileName: fileName,
    );
    if (isClosed) return;

    switch (result) {
      case Success(:final data):
        try {
          await _realtime.sendMessage(
            chatRoomId: _chatRoomId,
            text: fileName,
            messageType: 'Image',
            attachmentUrl: data,
          );
          if (!isClosed) emit(state.copyWith(isUploading: false));
        } catch (_) {
          _emitImageError(ChatImageError.uploadFailed);
        }
      case Failure():
        _emitImageError(ChatImageError.uploadFailed);
    }
  }

  void _emitImageError(ChatImageError error) {
    if (isClosed) return;
    emit(
      state.copyWith(
        isUploading: false,
        imageError: error,
        imageErrorCount: state.imageErrorCount + 1,
      ),
    );
  }

  @override
  Future<void> close() async {
    _reconnectTimer?.cancel();
    await _messageSubscription?.cancel();
    await _statusSubscription?.cancel();
    await _realtime.dispose();
    return super.close();
  }
}
