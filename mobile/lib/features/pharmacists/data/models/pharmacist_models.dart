import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';

// Hand-written fromJson (no json_serializable), so no code generation here.

String? _cleanName(Object? value) {
  final text = value is String ? value.trim() : '';
  return text.isEmpty ? null : text;
}

class PharmacistModel extends PharmacistEntity {
  const PharmacistModel({
    required super.id,
    required super.userId,
    required super.fullName,
    required super.syndicateLicenseNumber,
    required super.specialization,
    required super.bio,
    required super.consultationFee,
    required super.isAvailableForRequests,
    required super.verifiedAtUtc,
  });

  factory PharmacistModel.fromJson(Map<String, dynamic> json) {
    final verifiedAt = json['verifiedAtUtc'];
    return PharmacistModel(
      id: json['id'] as String,
      userId: json['userId'] as String,
      fullName: _cleanName(json['fullName']),
      syndicateLicenseNumber: json['syndicateLicenseNumber'] as String? ?? '',
      specialization: json['specialization'] as String? ?? '',
      bio: json['bio'] as String?,
      consultationFee: (json['consultationFee'] as num?)?.toDouble() ?? 0,
      isAvailableForRequests: json['isAvailableForRequests'] as bool? ?? false,
      verifiedAtUtc: verifiedAt is String
          ? DateTime.tryParse(verifiedAt)
          : null,
    );
  }
}

/// Response of `GET /api/consultations/consultants`.
class PagedPharmacistsModel extends PagedPharmacistsEntity {
  const PagedPharmacistsModel({
    required super.items,
    required super.pageNumber,
    required super.totalPages,
    required super.totalCount,
    required super.hasNextPage,
  });

  factory PagedPharmacistsModel.fromJson(Map<String, dynamic> json) {
    final rawItems = json['items'] as List<dynamic>? ?? const [];
    final items = rawItems
        .map((e) => PharmacistModel.fromJson(e as Map<String, dynamic>))
        .toList();
    return PagedPharmacistsModel(
      items: items,
      pageNumber: (json['pageNumber'] as num?)?.toInt() ?? 1,
      totalPages: (json['totalPages'] as num?)?.toInt() ?? 1,
      totalCount: (json['totalCount'] as num?)?.toInt() ?? items.length,
      hasNextPage: json['hasNextPage'] as bool? ?? false,
    );
  }
}
