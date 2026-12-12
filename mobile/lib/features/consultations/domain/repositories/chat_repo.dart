import 'dart:typed_data';

import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/entities/chat_message_entity.dart';

abstract class ChatRepo {
  /// The most recent messages of a consultation, oldest first.
  Future<ApiResult<List<ChatMessageEntity>>> getLatestMessages(
    String consultationId,
  );

  /// Uploads a photo and returns the server path to send in the message.
  Future<ApiResult<String>> uploadImage({
    required String consultationId,
    required Uint8List bytes,
    required String fileName,
  });

  /// Downloads a protected attachment (needs the login token).
  Future<ApiResult<Uint8List>> downloadAttachment(String attachmentUrl);
}
