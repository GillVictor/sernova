import 'package:flutter/material.dart';

import '../../../../core/l10n/strings.dart';
import '../../../../core/theme/app_colors.dart';

/// What is written on a photo of the gallery: an article, its price and
/// whether it can be ordered (D75).
class GalleryCaption {
  const GalleryCaption({required this.title, this.price, required this.available});
  final String title;
  final String? price;
  final bool available;
}

/// Swipeable photos with a "1 / 6" counter (shown when there are several).
/// [captions], when given, has one entry per photo.
class PhotoGallery extends StatefulWidget {
  const PhotoGallery({super.key, required this.urls, this.captions});
  final List<String> urls;
  final List<GalleryCaption>? captions;

  @override
  State<PhotoGallery> createState() => _PhotoGalleryState();
}

class _PhotoGalleryState extends State<PhotoGallery> {
  int _index = 0;

  Widget get _placeholder => Container(
        color: AppColors.iconBubble,
        alignment: Alignment.center,
        child: const Icon(Icons.image_outlined, size: 56, color: AppColors.muted),
      );

  @override
  Widget build(BuildContext context) {
    final urls = widget.urls;
    return ClipRRect(
      borderRadius: BorderRadius.circular(28),
      child: AspectRatio(
        aspectRatio: 4 / 3,
        child: Stack(fit: StackFit.expand, children: [
          if (urls.isEmpty)
            _placeholder
          else
            PageView.builder(
              itemCount: urls.length,
              onPageChanged: (i) => setState(() => _index = i),
              itemBuilder: (_, i) {
                final caption = widget.captions != null && i < widget.captions!.length ? widget.captions![i] : null;
                final image = Image.network(
                  urls[i],
                  fit: BoxFit.cover,
                  errorBuilder: (_, __, ___) => _placeholder,
                );
                return caption == null ? image : Stack(fit: StackFit.expand, children: [image, _Caption(caption: caption)]);
              },
            ),
          if (urls.length > 1)
            Positioned(
              right: 16,
              bottom: 16,
              child: Container(
                padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 6),
                decoration: BoxDecoration(
                  color: const Color(0xCC1B1B1B),
                  borderRadius: BorderRadius.circular(20),
                ),
                child: Text(
                  Strings.t('detail.photoCounter',
                      params: {'current': _index + 1, 'total': urls.length}),
                  style: const TextStyle(
                      color: Colors.white, fontWeight: FontWeight.w700, fontSize: 13),
                ),
              ),
            ),
        ]),
      ),
    );
  }
}

class _Caption extends StatelessWidget {
  const _Caption({required this.caption});
  final GalleryCaption caption;

  @override
  Widget build(BuildContext context) {
    return Align(
      alignment: Alignment.bottomLeft,
      child: Container(
        key: const Key('gallery-caption'),
        width: double.infinity,
        padding: const EdgeInsets.fromLTRB(16, 28, 96, 16),
        decoration: const BoxDecoration(
          gradient: LinearGradient(
            begin: Alignment.topCenter,
            end: Alignment.bottomCenter,
            colors: [Color(0x00000000), Color(0xB3000000)],
          ),
        ),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
          Text(caption.title,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w800, fontSize: 16)),
          const SizedBox(height: 2),
          Text(
            [
              if (caption.price != null) caption.price!,
              Strings.t(caption.available ? 'detail.itemAvailable' : 'detail.itemUnavailable'),
            ].join(' · '),
            style: TextStyle(
                color: caption.available ? Colors.white : const Color(0xFFFFB4A9), fontWeight: FontWeight.w600, fontSize: 13),
          ),
        ]),
      ),
    );
  }
}
