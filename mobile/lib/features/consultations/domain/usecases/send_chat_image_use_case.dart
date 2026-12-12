import 'dart:typed_data';

import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/chat_repo.dart';

/// Uploads a photo for a consultation. The caller then sends a chat message
/// of type Image that points at the returned path.
class SendChatImageUseCase {
  final ChatRepo _chatRepo;

  SendChatImageUseCase(this._chatRepo);

  Future<ApiResult<String>> call({
    required String consultationId,
    required Uint8List bytes,
    required String fileName,
  }) {
    return _chatRepo.uploadImage(
      consultationId: consultationId,
      bytes: bytes,
      fileName: fileName,
    );
  }
}
