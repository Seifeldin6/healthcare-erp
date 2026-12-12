import 'dart:typed_data';

import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/chat_repo.dart';

class LoadChatAttachmentUseCase {
  final ChatRepo _chatRepo;

  LoadChatAttachmentUseCase(this._chatRepo);

  Future<ApiResult<Uint8List>> call(String attachmentUrl) {
    return _chatRepo.downloadAttachment(attachmentUrl);
  }
}
