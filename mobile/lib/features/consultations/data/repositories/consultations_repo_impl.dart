// import 'package:healthcare_app/core/networking/api_error_handler.dart';
// import 'package:healthcare_app/core/networking/api_result.dart';
// import 'package:healthcare_app/features/consultations/data/datasources/consultation_remote_data_source.dart';
// import 'package:healthcare_app/features/consultations/domain/entities/consultation_details_entity.dart';
// import 'package:healthcare_app/features/consultations/domain/entities/consultations_page_entity.dart';
// import 'package:healthcare_app/features/consultations/domain/repositories/consultations_repo.dart';

// class ConsultationsRepoImpl implements ConsultationsRepo {
//   final ConsultationApiService _apiService;

//   ConsultationsRepoImpl(this._apiService);

//   @override
//   Future<ApiResult<ConsultationsPageEntity>> getMyConsultations({
//     required int pageNumber,
//     required int pageSize,
//   }) async {
//     try {
//       final response = await _apiService.getMyConsultations(
//         pageNumber,
//         pageSize,
//       );
//       return ApiResult.success(response.toEntity());
//     } catch (error) {
//       return ApiResult.failure(ApiErrorHandler.handle(error));
//     }
//   }

//   @override
//   Future<ApiResult<ConsultationDetailsEntity>> getConsultationById(
//     String id,
//   ) async {
//     try {
//       final response = await _apiService.getConsultationById(id);
//       return ApiResult.success(response.toEntity());
//     } catch (error) {
//       return ApiResult.failure(ApiErrorHandler.handle(error));
//     }
//   }
// }

import 'package:healthcare_app/core/networking/api_error_handler.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/data/datasources/consultation_remote_data_source.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_details_entity.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultations_page_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/consultations_repo.dart';

class ConsultationsRepoImpl implements ConsultationsRepo {
  final ConsultationApiService _apiService;

  ConsultationsRepoImpl(this._apiService);

  static final List<ConsultationEntity> _mockConsultations =
      _generateMockData();

  static List<ConsultationEntity> _generateMockData() {
    const doctors = <String?>[
      'Dr. Ahmed Mansour',
      'Dr. Sara El-Masry',
      'Dr. Omar Hassan',
      'Dr. Mona Khalil',
      'Dr. Youssef Nabil',
      'Dr. Nourhan Adel',
      'Dr. Tarek El-Sayed',
      'Dr. Salma Mahmoud',
      'Dr. Karim Fathy',
      null,
    ];

    const symptomsList = <String>[
      'Severe headache and mild fever for the past 2 days',
      'Drug interaction check between Augmentin 1g and Panadol Extra',
      'Stomach acidity after meals, bloating, and mild nausea',
      'Skin rash on forearm after using a new topical cream',
      'Recommended daily dosage for Vitamin D3 5000 IU and Magnesium',
      'Dry cough at night without fever for 5 days',
      'Lower back pain radiating slightly to the left leg',
      'Sudden dizziness and fatigue when standing up quickly',
      'Allergic rhinitis symptoms: sneezing and itchy watery eyes',
      'Follow-up on recent CBC and HbA1c blood test results',
      'Insomnia and difficulty falling asleep over the last two weeks',
      'Mild earache and blocked sensation after swimming',
    ];

    const statuses = <(ConsultationStatus, String)>[
      (ConsultationStatus.completed, 'Completed'),
      (ConsultationStatus.activeChat, 'ActiveChat'),
      (ConsultationStatus.completed, 'Completed'),
      (ConsultationStatus.pending, 'PendingApproval'),
      (ConsultationStatus.completed, 'Completed'),
      (ConsultationStatus.activeChat, 'Confirmed'),
      (ConsultationStatus.expired, 'Expired'),
      (ConsultationStatus.pending, 'AcceptedAwaitingPayment'),
      (ConsultationStatus.cancelled, 'Cancelled'),
      (ConsultationStatus.rejected, 'Rejected'),
      (ConsultationStatus.activeChat, 'InVideoCall'),
      (ConsultationStatus.unknown, 'UnderReview'),
    ];

    const fees = <double>[80, 100, 120, 150, 180, 200, 250];

    final now = DateTime.now();

    return List.generate(100, (index) {
      final id = index + 1;

      final statusPair = index < 20
          ? (index % 3 == 0
                ? (ConsultationStatus.activeChat, 'ActiveChat')
                : index == 7
                ? (ConsultationStatus.pending, 'PendingApproval')
                : (ConsultationStatus.completed, 'Completed'))
          : statuses[(index * 7) % statuses.length];

      return ConsultationEntity(
        id: '$id',
        consultantProfileId: 'c${(index % 10) + 1}',
        consultantName: doctors[index % doctors.length],
        symptoms: '(#$id) ${symptomsList[index % symptomsList.length]}',
        status: statusPair.$1,
        rawStatus: statusPair.$2,
        fee: fees[index % fees.length],
        requestedAt: index % 23 == 0
            ? null
            : now.subtract(Duration(minutes: (index + 1) * 47)),
      );
    });
  }

  @override
  Future<ApiResult<ConsultationsPageEntity>> getMyConsultations({
    required int pageNumber,
    required int pageSize,
  }) async {
    try {
      await Future<void>.delayed(const Duration(milliseconds: 500));

      final startIndex = (pageNumber - 1) * pageSize;
      if (startIndex >= _mockConsultations.length) {
        return ApiResult.success(
          ConsultationsPageEntity(
            items: const [],
            pageNumber: pageNumber,
            hasNextPage: false,
          ),
        );
      }

      final endIndex = (startIndex + pageSize).clamp(
        0,
        _mockConsultations.length,
      );
      final pageItems = _mockConsultations.sublist(startIndex, endIndex);
      final hasNextPage = endIndex < _mockConsultations.length;

      return ApiResult.success(
        ConsultationsPageEntity(
          items: pageItems,
          pageNumber: pageNumber,
          hasNextPage: hasNextPage,
        ),
      );
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }

  @override
  Future<ApiResult<ConsultationDetailsEntity>> getConsultationById(
    String id,
  ) async {
    try {
      await Future<void>.delayed(const Duration(milliseconds: 500));

      final match = _mockConsultations.where((c) => c.id == id).firstOrNull;
      final base = match ?? _mockConsultations.first;
      final now = DateTime.now().toUtc();
      final requestedAt =
          base.requestedAt ?? now.subtract(const Duration(minutes: 15));

      return ApiResult.success(
        ConsultationDetailsEntity(
          id: base.id,
          consultantProfileId: base.consultantProfileId,
          consultantName: base.consultantName ?? 'Dr. Mariam Adel',
          consultantSpecialization: 'Clinical Pharmacy',
          symptoms: base.symptoms,
          clinicalSummaryShared: true,
          status: base.status,
          rawStatus: base.rawStatus,
          agreedFee: base.status == ConsultationStatus.pending
              ? null
              : base.fee,
          rejectionReason: base.status == ConsultationStatus.rejected
              ? 'Your symptoms need an in-person check first. Please see a doctor before starting any sleep aid.'
              : null,
          requestedAt: requestedAt,
          expiresAt: base.status == ConsultationStatus.pending
              ? now.add(const Duration(minutes: 18))
              : null,
          acceptedAt:
              base.status == ConsultationStatus.acceptedAwaitingPayment ||
                  base.status == ConsultationStatus.activeChat ||
                  base.status == ConsultationStatus.completed
              ? requestedAt.add(const Duration(minutes: 8))
              : null,
          cancelledAt: base.status == ConsultationStatus.rejected
              ? requestedAt.add(const Duration(minutes: 11))
              : null,
        ),
      );
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }
}
