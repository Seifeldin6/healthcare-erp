import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/consultations/domain/entities/chat_message_entity.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/chat_image_view.dart';

/// One chat message. The patient's own messages sit at the end side.
class ChatBubble extends StatelessWidget {
  const ChatBubble({super.key, required this.message});

  final ChatMessageEntity message;

  @override
  Widget build(BuildContext context) {
    final mine = message.isFromPatient;
    final sentAt = message.sentAtUtc?.toLocal();
    final time = sentAt == null
        ? ''
        : TimeOfDay.fromDateTime(sentAt).format(context);

    final radius = Radius.circular(16.r);
    final small = Radius.circular(4.r);

    return Align(
      alignment: mine
          ? AlignmentDirectional.centerEnd
          : AlignmentDirectional.centerStart,
      child: ConstrainedBox(
        constraints: BoxConstraints(maxWidth: 280.w),
        child: Container(
          margin: EdgeInsets.only(bottom: AppDimensions.spacing8.h),
          padding: EdgeInsets.symmetric(
            horizontal: AppDimensions.spacing12.w,
            vertical: AppDimensions.spacing8.h,
          ),
          decoration: BoxDecoration(
            color: mine ? AppColors.primary : AppColors.surface,
            border: mine ? null : Border.all(color: AppColors.line),
            borderRadius: BorderRadiusDirectional.only(
              topStart: radius,
              topEnd: radius,
              bottomStart: mine ? radius : small,
              bottomEnd: mine ? small : radius,
            ),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (message.isImage)
                ChatImageView(attachmentUrl: message.attachmentUrl!)
              else
                Text(
                  message.messageContent,
                  style: AppTextStyles.body16InkRegular.copyWith(
                    color: mine ? Colors.white : AppColors.ink,
                  ),
                ),
              if (time.isNotEmpty) ...[
                SizedBox(height: AppDimensions.spacing4.h),
                Text(
                  time,
                  style: AppTextStyles.caption12MutedRegular.copyWith(
                    color: mine ? Colors.white70 : AppColors.muted,
                  ),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}
