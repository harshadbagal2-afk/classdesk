import 'dart:async';
import 'dart:io';

import 'package:chewie/chewie.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:video_player/video_player.dart';
import 'package:wakelock_plus/wakelock_plus.dart';

import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/student_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import 'material_access.dart';
import 'material_actions.dart';
import 'material_downloads.dart';
import 'material_types.dart';
import 'material_widgets.dart';

const List<double> _kSpeeds = [0.5, 0.75, 1, 1.25, 1.5, 1.75, 2];

String _speedText(double s) {
  final text = s.toStringAsFixed(2).replaceAll(RegExp(r'\.?0+$'), '');
  return '$text×';
}

/// Plays an uploaded lecture video in the app (streams the signed link, or the offline copy).
class MaterialVideoScreen extends ConsumerStatefulWidget {
  const MaterialVideoScreen({super.key, required this.material});

  final StudyMaterialDto material;

  @override
  ConsumerState<MaterialVideoScreen> createState() => _MaterialVideoScreenState();
}

class _MaterialVideoScreenState extends ConsumerState<MaterialVideoScreen> {
  VideoPlayerController? _video;
  ChewieController? _chewie;
  bool _loading = true;
  String? _error;
  bool _playingOffline = false;
  bool _triedStreamFallback = false;
  Duration _resumeAt = Duration.zero;
  double _speed = 1;
  bool _wakelockOn = false;
  int _generation = 0;

  StudyMaterialDto get m => widget.material;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) _load();
    });
  }

  @override
  void dispose() {
    _generation++;
    _video?.removeListener(_onVideoEvent);
    _chewie?.dispose();
    _video?.dispose();
    if (_wakelockOn) unawaited(WakelockPlus.disable());
    // Back to the app's normal orientation (the player locks portrait after full screen).
    unawaited(SystemChrome.setPreferredOrientations(const <DeviceOrientation>[]));
    super.dispose();
  }

  /// (Re)creates the player. [forceRefresh] asks the server for a new signed link — used by
  /// "Try again" because the old link may have expired.
  Future<void> _load({bool forceRefresh = false, bool preferStream = false}) async {
    final generation = ++_generation;
    _rememberPosition();
    final oldVideo = _video;
    final oldChewie = _chewie;
    oldVideo?.removeListener(_onVideoEvent);
    setState(() {
      _video = null;
      _chewie = null;
      _loading = true;
      _error = null;
    });
    if (oldVideo != null || oldChewie != null) {
      // Dispose after the old player has left the widget tree.
      WidgetsBinding.instance.addPostFrameCallback((_) {
        oldChewie?.dispose();
        oldVideo?.dispose();
      });
    }
    _setWakelock(false);

    VideoPlayerController? controller;
    try {
      final offlinePath = preferStream ? null : ref.read(materialDownloadsProvider).offlinePathFor(m);
      if (offlinePath != null && await File(offlinePath).exists()) {
        controller = VideoPlayerController.file(File(offlinePath));
        _playingOffline = true;
      } else {
        final access = await ref.read(materialAccessServiceProvider).get(m.id, forceRefresh: forceRefresh);
        controller = VideoPlayerController.networkUrl(Uri.parse(access.streamUrl));
        _playingOffline = false;
      }
      await controller.initialize();
      if (!mounted || generation != _generation) {
        await controller.dispose();
        return;
      }
      if (_speed != 1) await controller.setPlaybackSpeed(_speed);
      controller.addListener(_onVideoEvent);
      final chewie = _buildChewie(controller);
      setState(() {
        _video = controller;
        _chewie = chewie;
        _loading = false;
      });
    } on ApiException catch (e) {
      await controller?.dispose();
      if (!mounted || generation != _generation) return;
      setState(() {
        _loading = false;
        _error = context.tr(e.message);
      });
    } catch (_) {
      await controller?.dispose();
      if (!mounted || generation != _generation) return;
      if (_playingOffline && !_triedStreamFallback) {
        // The downloaded copy could not be played (damaged?) — stream it instead.
        _triedStreamFallback = true;
        return _load(preferStream: true);
      }
      setState(() {
        _loading = false;
        _error = context.tr('This video could not be played. Check your internet and try again.');
      });
    }
  }

  void _retry() {
    final chewie = _chewie;
    if (chewie != null && chewie.isFullScreen) chewie.exitFullScreen();
    _load(forceRefresh: true);
  }

  void _rememberPosition() {
    final value = _video?.value;
    if (value == null || !value.isInitialized) return;
    if (value.position > Duration.zero) _resumeAt = value.position;
    _speed = value.playbackSpeed;
  }

  void _onVideoEvent() {
    final value = _video?.value;
    if (value == null) return;
    _setWakelock(value.isPlaying);
  }

  /// Keeps the screen on while the lecture is playing.
  void _setWakelock(bool on) {
    if (on == _wakelockOn) return;
    _wakelockOn = on;
    unawaited(on ? WakelockPlus.enable() : WakelockPlus.disable());
  }

  ChewieController _buildChewie(VideoPlayerController controller) {
    final duration = controller.value.duration;
    final progressColors = ChewieProgressColors(
      playedColor: ClassDeskColors.brand500,
      handleColor: ClassDeskColors.brand300,
      bufferedColor: Colors.white.withValues(alpha: 0.38),
      backgroundColor: Colors.white.withValues(alpha: 0.18),
    );
    return ChewieController(
      videoPlayerController: controller,
      autoPlay: true,
      startAt: _resumeAt > Duration.zero && _resumeAt < duration ? _resumeAt : null,
      aspectRatio: controller.value.aspectRatio > 0 ? controller.value.aspectRatio : 16 / 9,
      allowFullScreen: true,
      allowMuting: true,
      allowPlaybackSpeedChanging: true,
      playbackSpeeds: _kSpeeds,
      allowedScreenSleep: false,
      deviceOrientationsAfterFullScreen: const [DeviceOrientation.portraitUp],
      materialProgressColors: progressColors,
      cupertinoProgressColors: progressColors,
      placeholder: const ColoredBox(color: Colors.black),
      optionsTranslation: OptionsTranslation(
        playbackSpeedButtonText: context.tr('Playback speed'),
        subtitlesButtonText: context.tr('Subtitles'),
        cancelButtonText: context.tr('Cancel'),
      ),
      errorBuilder: (ctx, _) => _PlayerMessage(
        icon: Icons.wifi_off_rounded,
        message: ctx.tr('Playback stopped. Check your internet and try again.'),
        actionLabel: ctx.tr('Try Again'),
        onAction: _retry,
      ),
    );
  }

  Future<void> _pickSpeed() async {
    final video = _video;
    if (video == null) return;
    final current = video.value.playbackSpeed;
    final picked = await showModalBottomSheet<double>(
      context: context,
      showDragHandle: true,
      builder: (ctx) => SafeArea(
        child: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Padding(
                padding: const EdgeInsets.fromLTRB(20, 0, 20, 8),
                child: Text(ctx.tr('Playback speed'), style: Theme.of(ctx).textTheme.titleMedium),
              ),
              for (final s in _kSpeeds)
                ListTile(
                  title: Text(s == 1 ? ctx.tr('Normal') : _speedText(s)),
                  trailing: (s - current).abs() < 0.01 ? const Icon(Icons.check_rounded) : null,
                  onTap: () => Navigator.pop(ctx, s),
                ),
            ],
          ),
        ),
      ),
    );
    if (picked == null || !mounted || _video != video) return;
    _speed = picked;
    await video.setPlaybackSpeed(picked);
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final t = ref.watch(termsProvider);
    final classSection = m.classSectionLabel(t);
    final description = (m.description ?? '').trim();
    final chewie = _chewie;
    final video = _video;

    Widget player;
    if (_error != null) {
      player = _PlayerMessage(
        icon: Icons.error_outline_rounded,
        message: _error!,
        actionLabel: context.tr('Try Again'),
        onAction: _retry,
      );
    } else if (_loading || chewie == null) {
      player = const Center(child: CircularProgressIndicator(color: Colors.white));
    } else {
      // One-shot fade-in when the player is ready (keyed to the controller, so nothing old is kept).
      player = FadeSlideIn(
        key: ObjectKey(chewie),
        offset: Offset.zero,
        duration: const Duration(milliseconds: 320),
        child: Chewie(controller: chewie),
      );
    }

    return Scaffold(
      appBar: AppBar(title: Text(context.tr('Video'))),
      body: Column(
        children: [
          ColoredBox(
            color: Colors.black,
            child: AspectRatio(
              aspectRatio: _playerAspectRatio(),
              child: player,
            ),
          ),
          Expanded(
            child: EntranceScope(
              child: ListView(
              padding: const EdgeInsets.fromLTRB(16, 16, 16, 28),
              children: staggered([
                Text(m.title, style: theme.textTheme.titleLarge),
                const SizedBox(height: 4),
                Text(
                  [m.subjectName, m.teacherName].where((s) => s.trim().isNotEmpty).join(' · '),
                  style: theme.textTheme.bodyMedium?.copyWith(color: theme.colorScheme.onSurfaceVariant),
                ),
                if (classSection.isNotEmpty) ...[
                  const SizedBox(height: 2),
                  Text(classSection, style: theme.textTheme.bodySmall),
                ],
                const SizedBox(height: 14),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  children: [
                    if (video != null)
                      ValueListenableBuilder<VideoPlayerValue>(
                        valueListenable: video,
                        builder: (ctx, value, _) => ActionChip(
                          avatar: const Icon(Icons.speed_rounded, size: 18),
                          label: Text(ctx.tr('Speed {speed}', {'speed': _speedText(value.playbackSpeed)})),
                          tooltip: ctx.tr('Playback speed'),
                          onPressed: _pickSpeed,
                        ),
                      ),
                    if (_playingOffline && video != null)
                      StatusPill(label: context.tr('Playing offline'), color: ClassDeskColors.emerald, dot: true),
                  ],
                ),
                const SizedBox(height: 12),
                _VideoDownloadControl(material: m),
                if (description.isNotEmpty) ...[
                  const Divider(height: 32),
                  SelectableText(description, style: theme.textTheme.bodyMedium?.copyWith(height: 1.5)),
                ],
              ], offset: const Offset(0, 10)),
              ),
            ),
          ),
        ],
      ),
    );
  }

  double _playerAspectRatio() {
    final ratio = _video?.value.aspectRatio ?? 0;
    // Very tall (phone-recorded) videos would push the details off screen — cap at 4:5.
    if (ratio <= 0) return 16 / 9;
    return ratio < 0.8 ? 0.8 : ratio;
  }
}

/// Download for offline / progress / downloaded state under the player.
class _VideoDownloadControl extends ConsumerWidget {
  const _VideoDownloadControl({required this.material});

  final StudyMaterialDto material;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final m = material;
    final theme = Theme.of(context);
    final (downloaded, transfer) = ref.watch(
      materialDownloadsProvider.select((s) => (s.isDownloaded(m), s.transferFor(m))),
    );
    final access = ref.read(materialAccessServiceProvider).peek(m.id);
    final allowed = access?.canDownload ?? m.allowDownload;

    if (transfer != null && !transfer.toCache) {
      return MaterialTransferBar(
        transfer: transfer,
        onCancel: () => ref.read(materialDownloadsProvider.notifier).cancel(m),
      );
    }
    if (downloaded) {
      return Row(
        children: [
          const Icon(Icons.offline_pin_rounded, color: ClassDeskColors.emerald, size: 20),
          const SizedBox(width: 8),
          Expanded(child: Text(context.tr('Downloaded — you can watch it without internet.'))),
          TextButton(
            onPressed: () => removeMaterialDownload(context, ref, m),
            child: Text(context.tr('Remove')),
          ),
        ],
      );
    }
    if (allowed) {
      return Align(
        alignment: Alignment.centerLeft,
        child: FilledButton.tonalIcon(
          onPressed: () => downloadMaterial(context, ref, m),
          icon: const Icon(Icons.download_for_offline_outlined),
          label: Text(
            m.attachmentSizeBytes != null && m.attachmentSizeBytes! > 0
                ? context.tr('Download for offline ({size})', {'size': formatFileSize(context, m.attachmentSizeBytes!)})
                : context.tr('Download for offline'),
          ),
        ),
      );
    }
    return Row(
      children: [
        Icon(Icons.lock_outline_rounded, size: 18, color: theme.colorScheme.onSurfaceVariant),
        const SizedBox(width: 8),
        Expanded(
          child: Text(
            context.tr('Watch-only: downloads are turned off for this video.'),
            style: theme.textTheme.bodySmall,
          ),
        ),
      ],
    );
  }
}

class _PlayerMessage extends StatelessWidget {
  const _PlayerMessage({required this.icon, required this.message, required this.actionLabel, required this.onAction});

  final IconData icon;
  final String message;
  final String actionLabel;
  final VoidCallback onAction;

  @override
  Widget build(BuildContext context) {
    return ColoredBox(
      color: Colors.black,
      child: Center(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(20),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(icon, color: Colors.white70, size: 36),
              const SizedBox(height: 10),
              Text(
                message,
                textAlign: TextAlign.center,
                style: const TextStyle(color: Colors.white, fontSize: 14, height: 1.4),
              ),
              const SizedBox(height: 14),
              FilledButton.icon(
                onPressed: onAction,
                icon: const Icon(Icons.refresh_rounded),
                label: Text(actionLabel),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
