import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/di/dependency_injection.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/chat_realtime_client.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/chat_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/chat_state.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/chat_bubble.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:image_picker/image_picker.dart';

/// Chat between the patient and the pharmacist of a paid consultation.
class ConsultationChatScreen extends StatelessWidget {
  const ConsultationChatScreen({
    super.key,
    required this.consultationId,
    required this.chatRoomId,
    required this.isReadOnly,
  });

  final String consultationId;
  final String chatRoomId;
  final bool isReadOnly;

  @override
  Widget build(BuildContext context) {
    return BlocProvider<ChatCubit>(
      create: (_) => getIt<ChatCubit>()
        ..start(
          consultationId: consultationId,
          chatRoomId: chatRoomId,
          isReadOnly: isReadOnly,
        ),
      child: const _ChatView(),
    );
  }
}

class _ChatView extends StatefulWidget {
  const _ChatView();

  @override
  State<_ChatView> createState() => _ChatViewState();
}

class _ChatViewState extends State<_ChatView> {
  final TextEditingController _controller = TextEditingController();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  final ImagePicker _picker = ImagePicker();

  Future<void> _pickImage() async {
    final cubit = context.read<ChatCubit>();
    try {
      final picked = await _picker.pickImage(
        source: ImageSource.gallery,
        maxWidth: 1920,
        imageQuality: 85,
      );
      if (picked == null) return;
      final bytes = await picked.readAsBytes();
      var name = picked.name;
      if (!RegExp(
        r'\.(jpe?g|png|webp)$',
        caseSensitive: false,
      ).hasMatch(name)) {
        name = '$name.jpg';
      }
      await cubit.sendImage(bytes: bytes, fileName: name);
    } catch (_) {
      // The picker was cancelled or the file could not be read.
    }
  }

  void _send() {
    final text = _controller.text;
    if (text.trim().isEmpty) return;
    _controller.clear();
    context.read<ChatCubit>().send(text);
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return MultiBlocListener(
      listeners: [
        BlocListener<ChatCubit, ChatState>(
          listenWhen: (previous, current) =>
              previous.sendErrorCount != current.sendErrorCount,
          listener: (context, state) {
            ScaffoldMessenger.of(context)
              ..hideCurrentSnackBar()
              ..showSnackBar(SnackBar(content: Text(s.chatSendFailed)));
          },
        ),
        BlocListener<ChatCubit, ChatState>(
          listenWhen: (previous, current) =>
              previous.imageErrorCount != current.imageErrorCount,
          listener: (context, state) {
            final text = state.imageError == ChatImageError.tooLarge
                ? s.chatImageTooLarge
                : s.chatImageUploadFailed;
            ScaffoldMessenger.of(context)
              ..hideCurrentSnackBar()
              ..showSnackBar(SnackBar(content: Text(text)));
          },
        ),
      ],
      child: Scaffold(
        appBar: AppBar(title: Text(s.chatTitle)),
        body: SafeArea(
          child: BlocBuilder<ChatCubit, ChatState>(
            builder: (context, state) {
              switch (state.view) {
                case ChatView.loading:
                  return const Center(child: CircularProgressIndicator());
                case ChatView.failure:
                  return _ErrorView(message: state.errorMessage ?? '');
                case ChatView.ready:
                  return Column(
                    children: [
                      if (!state.isReadOnly &&
                          state.connection != ChatConnectionStatus.connected)
                        _ConnectionBanner(status: state.connection),
                      Expanded(child: _MessageList(state: state)),
                      if (state.isReadOnly)
                        const _ReadOnlyNotice()
                      else
                        _Composer(
                          controller: _controller,
                          enabled:
                              state.connection ==
                              ChatConnectionStatus.connected,
                          onSend: _send,
                          onAttach: _pickImage,
                          uploading: state.isUploading,
                        ),
                    ],
                  );
              }
            },
          ),
        ),
      ),
    );
  }
}

class _MessageList extends StatelessWidget {
  const _MessageList({required this.state});

  final ChatState state;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final messages = state.messages;

    if (messages.isEmpty) {
      return Center(
        child: Padding(
          padding: EdgeInsets.all(AppDimensions.spacing24.w),
          child: Text(
            s.chatEmpty,
            textAlign: TextAlign.center,
            style: AppTextStyles.body14MutedRegular,
          ),
        ),
      );
    }

    // reverse: the newest message is at the bottom and the list starts there.
    return ListView.builder(
      reverse: true,
      padding: EdgeInsets.all(AppDimensions.spacing16.w),
      itemCount: messages.length,
      itemBuilder: (context, index) {
        final message = messages[messages.length - 1 - index];
        return ChatBubble(message: message);
      },
    );
  }
}

class _ConnectionBanner extends StatelessWidget {
  const _ConnectionBanner({required this.status});

  final ChatConnectionStatus status;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final connecting = status == ChatConnectionStatus.connecting;

    return Container(
      width: double.infinity,
      color: AppColors.noticeBg,
      padding: EdgeInsets.symmetric(
        horizontal: AppDimensions.spacing16.w,
        vertical: AppDimensions.spacing8.h,
      ),
      child: Text(
        connecting ? s.chatConnecting : s.chatReconnecting,
        textAlign: TextAlign.center,
        style: AppTextStyles.caption12MutedRegular,
      ),
    );
  }
}

class _ReadOnlyNotice extends StatelessWidget {
  const _ReadOnlyNotice();

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Container(
      width: double.infinity,
      color: AppColors.noticeBg,
      padding: EdgeInsets.all(AppDimensions.spacing16.w),
      child: Text(
        s.chatReadOnlyNotice,
        textAlign: TextAlign.center,
        style: AppTextStyles.caption12MutedRegular,
      ),
    );
  }
}

class _Composer extends StatelessWidget {
  const _Composer({
    required this.controller,
    required this.enabled,
    required this.onSend,
    required this.onAttach,
    required this.uploading,
  });

  final TextEditingController controller;
  final bool enabled;
  final VoidCallback onSend;
  final VoidCallback onAttach;
  final bool uploading;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Container(
      padding: EdgeInsets.fromLTRB(
        AppDimensions.spacing16.w,
        AppDimensions.spacing8.h,
        AppDimensions.spacing8.w,
        AppDimensions.spacing8.h,
      ),
      decoration: const BoxDecoration(
        color: AppColors.surface,
        border: Border(top: BorderSide(color: AppColors.line)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.end,
        children: [
          if (uploading)
            Padding(
              padding: EdgeInsets.all(AppDimensions.spacing12.w),
              child: SizedBox(
                width: 24.w,
                height: 24.w,
                child: const CircularProgressIndicator(strokeWidth: 2),
              ),
            )
          else
            IconButton(
              onPressed: enabled ? onAttach : null,
              tooltip: s.chatAttachTooltip,
              icon: const Icon(Icons.image_outlined),
              color: AppColors.primary,
            ),
          Expanded(
            child: TextField(
              controller: controller,
              enabled: enabled,
              minLines: 1,
              maxLines: 4,
              textInputAction: TextInputAction.newline,
              keyboardType: TextInputType.multiline,
              style: AppTextStyles.body16InkRegular,
              decoration: InputDecoration(
                hintText: s.chatMessageHint,
                hintStyle: AppTextStyles.label14MutedRegular,
              ),
            ),
          ),
          SizedBox(width: AppDimensions.spacing4.w),
          IconButton(
            onPressed: enabled ? onSend : null,
            icon: const Icon(Icons.send_rounded),
            color: AppColors.primary,
          ),
        ],
      ),
    );
  }
}

class _ErrorView extends StatelessWidget {
  const _ErrorView({required this.message});

  final String message;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Center(
      child: Padding(
        padding: EdgeInsets.all(AppDimensions.spacing24.w),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Text(
              s.chatLoadError,
              textAlign: TextAlign.center,
              style: AppTextStyles.label15InkBold,
            ),
            SizedBox(height: AppDimensions.spacing8.h),
            Text(
              message,
              textAlign: TextAlign.center,
              style: AppTextStyles.body14MutedRegular,
            ),
            SizedBox(height: AppDimensions.spacing16.h),
            AppPrimaryButton(
              text: s.tryAgainButton,
              onPressed: () => context.read<ChatCubit>().retry(),
            ),
          ],
        ),
      ),
    );
  }
}
