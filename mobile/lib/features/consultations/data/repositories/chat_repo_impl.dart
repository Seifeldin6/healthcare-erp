import 'dart:typed_data';

import 'package:healthcare_app/core/networking/api_error_handler.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/data/datasources/chat_api_service.dart';
import 'package:healthcare_app/features/consultations/domain/entities/chat_message_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/chat_repo.dart';

class ChatRepoImpl implements ChatRepo {
  final ChatApiService _apiService;

  ChatRepoImpl(this._apiService);

  static const int _pageSize = 100;

  @override
  Future<ApiResult<List<ChatMessageEntity>>> getLatestMessages(
    String consultationId,
  ) async {
    try {
      var page = await _apiService.getMessages(
        consultationId: consultationId,
        pageNumber: 1,
        pageSize: _pageSize,
      );
      // Messages come oldest first, so the newest ones are on the last page.
      if (page.totalPages > 1) {
        page = await _apiService.getMessages(
          consultationId: consultationId,
          pageNumber: page.totalPages,
          pageSize: _pageSize,
        );
      }
      return ApiResult.success(List<ChatMessageEntity>.from(page.items));
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }

  @override
  Future<ApiResult<String>> uploadImage({
    required String consultationId,
    required Uint8List bytes,
    required String fileName,
  }) async {
    try {
      final url = await _apiService.uploadAttachment(
        consultationId: consultationId,
        bytes: bytes,
        fileName: fileName,
      );
      return ApiResult.success(url);
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }

  @override
  Future<ApiResult<Uint8List>> downloadAttachment(String attachmentUrl) async {
    try {
      final bytes = await _apiService.downloadAttachment(attachmentUrl);
      return ApiResult.success(bytes);
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }
}
