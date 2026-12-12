import 'dart:async';
import 'dart:convert';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:healthcare_app/core/networking/api_constants.dart';
import 'package:healthcare_app/core/storage/secure_storage_helper.dart';
import 'package:healthcare_app/core/storage/storage_keys.dart';
import 'package:healthcare_app/features/consultations/data/models/chat_message_model.dart';
import 'package:healthcare_app/features/consultations/domain/entities/chat_message_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/chat_realtime_client.dart';
import 'package:web_socket_channel/web_socket_channel.dart';

/// Minimal SignalR client (JSON protocol over a WebSocket) for the
/// `/hubs/consultation` hub. It supports exactly what the chat needs:
/// JoinRoom, SendMessage and the ReceiveMessage event.
class ConsultationHubClient implements ChatRealtimeClient {
  ConsultationHubClient(this._dio, this._storage);

  static const String _separator = '\u001e';
  static const Duration _timeout = Duration(seconds: 10);
  static const Duration _pingEvery = Duration(seconds: 15);

  final Dio _dio;
  final SecureStorageHelper _storage;

  final StreamController<ChatMessageEntity> _messageController =
      StreamController<ChatMessageEntity>.broadcast();
  final StreamController<ChatConnectionStatus> _statusController =
      StreamController<ChatConnectionStatus>.broadcast();

  WebSocketChannel? _channel;
  StreamSubscription<dynamic>? _subscription;
  Timer? _pingTimer;
  Completer<void>? _handshake;
  final Map<String, Completer<void>> _pending = {};
  int _nextInvocationId = 0;
  String _buffer = '';
  int _session = 0;
  bool _disposed = false;

  @override
  Stream<ChatMessageEntity> get messages => _messageController.stream;

  @override
  Stream<ChatConnectionStatus> get status => _statusController.stream;

  void _emit(ChatConnectionStatus value) {
    if (!_disposed && !_statusController.isClosed) {
      _statusController.add(value);
    }
  }

  @override
  Future<void> connect(String chatRoomId) async {
    await _teardown();
    final session = ++_session;
    _emit(ChatConnectionStatus.connecting);

    try {
      final token = await _readToken();
      if (token == null || token.isEmpty) {
        throw StateError('Missing access token');
      }

      final connectionId = await _negotiate(token);
      final channel = WebSocketChannel.connect(_socketUri(connectionId, token));
      _channel = channel;
      await channel.ready;

      _handshake = Completer<void>();
      _subscription = channel.stream.listen(
        (data) => _onData(session, data),
        onError: (Object _) => _onClosed(session),
        onDone: () => _onClosed(session),
      );
      channel.sink.add('{"protocol":"json","version":1}$_separator');
      await _handshake!.future.timeout(_timeout);

      _pingTimer = Timer.periodic(_pingEvery, (_) {
        _channel?.sink.add('{"type":6}$_separator');
      });

      await _invoke('JoinRoom', [chatRoomId]);
      if (session != _session) return;
      _emit(ChatConnectionStatus.connected);
    } catch (error) {
      debugPrint('ConsultationHubClient : connect failed ($error)');
      if (session == _session) {
        _session++;
        await _teardown();
        _emit(ChatConnectionStatus.disconnected);
      }
      rethrow;
    }
  }

  @override
  Future<void> sendMessage({
    required String chatRoomId,
    required String text,
    String messageType = 'Text',
    String? attachmentUrl,
  }) {
    return _invoke('SendMessage', [
      chatRoomId,
      text,
      messageType,
      attachmentUrl,
    ]);
  }

  @override
  Future<void> disconnect() async {
    _session++;
    await _teardown();
  }

  @override
  Future<void> dispose() async {
    _disposed = true;
    _session++;
    await _teardown();
    await _messageController.close();
    await _statusController.close();
  }

  /// The token is already on the Dio instance (set at login and at app
  /// start), which is the most reliable place. Secure storage is only the
  /// fallback because on the web it can fail to decrypt after a restart.
  Future<String?> _readToken() async {
    final header = _dio.options.headers['Authorization'];
    if (header is String && header.startsWith('Bearer ')) {
      final token = header.substring(7).trim();
      if (token.isNotEmpty) return token;
    }
    try {
      return await _storage.getString(StorageKeys.userToken);
    } catch (error) {
      debugPrint('ConsultationHubClient : cannot read token ($error)');
      return null;
    }
  }

  Future<String> _negotiate(String token) async {
    final response = await _dio.post<dynamic>(
      '${ApiConstants.baseUrl}${ApiConstants.consultationHub}/negotiate',
      queryParameters: <String, dynamic>{'negotiateVersion': 1},
      options: Options(
        headers: <String, dynamic>{'Authorization': 'Bearer $token'},
      ),
    );
    final data = response.data;
    if (data is Map) {
      final id = data['connectionToken'] ?? data['connectionId'];
      if (id is String && id.isNotEmpty) return id;
    }
    throw StateError('Negotiate failed');
  }

  Uri _socketUri(String connectionId, String token) {
    final root = ApiConstants.baseUrl.replaceFirst(RegExp(r'/+$'), '');
    // http -> ws, https -> wss
    final wsRoot = root.replaceFirst(RegExp('^http'), 'ws');
    return Uri.parse('$wsRoot${ApiConstants.consultationHub}').replace(
      queryParameters: <String, String>{
        'id': connectionId,
        'access_token': token,
      },
    );
  }

  Future<void> _invoke(String target, List<Object?> arguments) async {
    final channel = _channel;
    if (channel == null) throw StateError('Not connected');

    final id = (++_nextInvocationId).toString();
    final completer = Completer<void>();
    _pending[id] = completer;

    channel.sink.add(
      jsonEncode(<String, Object?>{
            'type': 1,
            'invocationId': id,
            'target': target,
            'arguments': arguments,
          }) +
          _separator,
    );

    try {
      await completer.future.timeout(_timeout);
    } finally {
      _pending.remove(id);
    }
  }

  void _onData(int session, dynamic data) {
    if (session != _session || data is! String) return;

    _buffer += data;
    final frames = _buffer.split(_separator);
    _buffer = frames.removeLast(); // incomplete tail (usually empty)

    for (final frame in frames) {
      if (frame.isEmpty) continue;
      try {
        final decoded = jsonDecode(frame);
        if (decoded is Map) _handleFrame(session, decoded);
      } catch (error) {
        debugPrint('ConsultationHubClient : bad frame ($error)');
      }
    }
  }

  void _handleFrame(int session, Map<dynamic, dynamic> frame) {
    final handshake = _handshake;
    if (handshake != null && !handshake.isCompleted) {
      final error = frame['error'];
      if (error != null) {
        handshake.completeError(StateError(error.toString()));
      } else {
        handshake.complete();
      }
      return;
    }

    switch (frame['type']) {
      case 1: // invocation from the server
        if (frame['target'] == 'ReceiveMessage') {
          final arguments = frame['arguments'];
          if (arguments is List &&
              arguments.isNotEmpty &&
              arguments.first is Map) {
            _messageController.add(
              ChatMessageModel.fromJson(arguments.first as Map),
            );
          }
        }
      case 3: // completion of one of our invocations
        final completer = _pending.remove(frame['invocationId']?.toString());
        if (completer == null || completer.isCompleted) return;
        final error = frame['error'];
        if (error != null) {
          completer.completeError(StateError(error.toString()));
        } else {
          completer.complete();
        }
      case 7: // server closed the connection
        _onClosed(session);
      default: // 6 = ping, nothing to do
        break;
    }
  }

  void _onClosed(int session) {
    if (session != _session) return;
    _session++;
    unawaited(_teardown());
    _emit(ChatConnectionStatus.disconnected);
  }

  Future<void> _teardown() async {
    _pingTimer?.cancel();
    _pingTimer = null;

    final subscription = _subscription;
    _subscription = null;
    await subscription?.cancel();

    final channel = _channel;
    _channel = null;
    try {
      await channel?.sink.close();
    } catch (_) {}

    for (final completer in _pending.values) {
      if (!completer.isCompleted) {
        completer.completeError(StateError('Connection closed'));
      }
    }
    _pending.clear();

    final handshake = _handshake;
    _handshake = null;
    if (handshake != null && !handshake.isCompleted) {
      handshake.completeError(StateError('Connection closed'));
    }
    _buffer = '';
  }
}
