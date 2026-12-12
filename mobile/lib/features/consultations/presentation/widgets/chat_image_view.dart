import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/di/dependency_injection.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/load_chat_attachment_use_case.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// A photo from the chat. The file is protected, so it is downloaded with the
/// login token and shown from memory. Tap to open it full screen.
class ChatImageView extends StatefulWidget {
  const ChatImageView({super.key, required this.attachmentUrl});

  final String attachmentUrl;

  /// Keeps downloaded photos so scrolling the list does not download again.
  static final Map<String, Uint8List> _cache = <String, Uint8List>{};

  @override
  State<ChatImageView> createState() => _ChatImageViewState();
}

class _ChatImageViewState extends State<ChatImageView> {
  Uint8List? _bytes;
  bool _failed = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final cached = ChatImageView._cache[widget.attachmentUrl];
    if (cached != null) {
      _bytes = cached;
      return;
    }
    if (_failed) setState(() => _failed = false);
    final result = await getIt<LoadChatAttachmentUseCase>()(
      widget.attachmentUrl,
    );
    if (!mounted) return;
    switch (result) {
      case Success(:final data):
        ChatImageView._cache[widget.attachmentUrl] = data;
        setState(() => _bytes = data);
      case Failure():
        setState(() => _failed = true);
    }
  }

  void _openFullScreen(Uint8List bytes) {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => Scaffold(
          backgroundColor: Colors.black,
          appBar: AppBar(
            backgroundColor: Colors.black,
            foregroundColor: Colors.white,
          ),
          body: Center(child: InteractiveViewer(child: Image.memory(bytes))),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final size = 200.w;

    if (_failed) {
      return InkWell(
        onTap: _load,
        child: SizedBox(
          width: size,
          height: size * 0.6,
          child: Center(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                const Icon(Icons.broken_image_outlined, color: AppColors.muted),
                Text(
                  s.chatImageLoadFailed,
                  textAlign: TextAlign.center,
                  style: AppTextStyles.caption12MutedRegular,
                ),
              ],
            ),
          ),
        ),
      );
    }

    final bytes = _bytes;
    if (bytes == null) {
      return SizedBox(
        width: size,
        height: size * 0.6,
        child: const Center(child: CircularProgressIndicator()),
      );
    }

    return GestureDetector(
      onTap: () => _openFullScreen(bytes),
      child: ClipRRect(
        borderRadius: BorderRadius.circular(8.r),
        child: Image.memory(
          bytes,
          width: size,
          fit: BoxFit.cover,
          errorBuilder: (_, _, _) => SizedBox(
            width: size,
            height: size * 0.6,
            child: const Icon(Icons.broken_image_outlined),
          ),
        ),
      ),
    );
  }
}
