import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';

class ConsultationsPageEntity {
  final List<ConsultationEntity> items;
  final int pageNumber;
  final bool hasNextPage;

  const ConsultationsPageEntity({
    required this.items,
    required this.pageNumber,
    required this.hasNextPage,
  });
}
