abstract final class ApiConstants {
  static const String baseUrl =
      'https://healthcare-erp-production.up.railway.app';

  static const String login = '/api/core/auth/login';
  static const String registerPatient = '/api/core/auth/register-patient';
  static const String patientClinicalSummary =
      '/api/core/patients/me/clinical-summary';
}
