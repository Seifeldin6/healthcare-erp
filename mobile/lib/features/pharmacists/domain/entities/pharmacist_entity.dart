/// Specialization values sent by the API.
abstract final class PharmacistSpecializations {
  static const String clinical = 'ClinicalPharmacy';
  static const String herbal = 'HerbalAndComplementaryMedicine';
}

class PharmacistEntity {
  /// The pharmacist profile id (this is what a consultation request needs).
  final String id;
  final String userId;

  /// Display name from the API (null when the server has none).
  final String? fullName;
  final String syndicateLicenseNumber;
  final String specialization;
  final String? bio;
  final double consultationFee;
  final bool isAvailableForRequests;

  /// When the syndicate credentials were approved (null if not provided).
  final DateTime? verifiedAtUtc;

  const PharmacistEntity({
    required this.id,
    required this.userId,
    required this.fullName,
    required this.syndicateLicenseNumber,
    required this.specialization,
    required this.bio,
    required this.consultationFee,
    required this.isAvailableForRequests,
    required this.verifiedAtUtc,
  });
}

class PagedPharmacistsEntity {
  final List<PharmacistEntity> items;
  final int pageNumber;
  final int totalPages;
  final int totalCount;
  final bool hasNextPage;

  const PagedPharmacistsEntity({
    required this.items,
    required this.pageNumber,
    required this.totalPages,
    required this.totalCount,
    required this.hasNextPage,
  });
}
