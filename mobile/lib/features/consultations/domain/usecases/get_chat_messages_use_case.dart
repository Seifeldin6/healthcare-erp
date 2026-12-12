import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/entities/chat_message_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/chat_repo.dart';

class GetChatMessagesUseCase {
  final ChatRepo _chatRepo;

  GetChatMessagesUseCase(this._chatRepo);

  Future<ApiResult<List<ChatMessageEntity>>> call(String consultationId) {
    return _chatRepo.getLatestMessages(consultationId);
  }
}
