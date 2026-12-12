import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/pay_consultation_use_case.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/payment_state.dart';

/// Pays the agreed fee of one accepted consultation.
class PaymentCubit extends Cubit<PaymentState> {
  final PayConsultationUseCase _pay;

  PaymentCubit(this._pay) : super(const PaymentState());

  Future<void> pay({
    required String consultationId,
    required double amount,
  }) async {
    if (state.isPaying) return;

    final attemptedAt = DateTime.now();
    emit(PaymentState(status: PaymentStatus.paying, attemptedAt: attemptedAt));

    final result = await _pay(consultationId: consultationId, amount: amount);
    if (isClosed) return;

    switch (result) {
      case Success(:final data):
        emit(
          PaymentState(
            status: PaymentStatus.success,
            receipt: data,
            attemptedAt: attemptedAt,
          ),
        );
      case Failure(:final errorHandler):
        emit(
          PaymentState(
            status: PaymentStatus.failure,
            errorMessage: errorHandler.message,
            attemptedAt: attemptedAt,
          ),
        );
    }
  }

  /// Back to the review screen after the failure screen was closed.
  void reset() {
    if (isClosed) return;
    emit(const PaymentState());
  }
}
