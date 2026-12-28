import 'dart:async';
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:pdfx/pdfx.dart';

import '../../app/i18n.dart';
import '../../app/theme.dart';
import '../../core/models/student_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import 'material_access.dart';
import 'material_actions.dart';
import 'material_downloads.dart';
import 'material_widgets.dart';

/// Reads a PDF in the app with pinch-zoom. Uses the offline copy when there is one, otherwise
/// fetches the file with the signed streaming link into the app cache (works even when the
/// teacher turned downloads off; Download/Share are only offered when allowed).
class MaterialPdfScreen extends ConsumerStatefulWidget {
  const MaterialPdfScreen({super.key, required this.material});

  final StudyMaterialDto material;

  @override
  ConsumerState<MaterialPdfScreen> createState() => _MaterialPdfScreenState();
}

class _MaterialPdfScreenState extends ConsumerState<MaterialPdfScreen> {
  PdfControllerPinch? _pdf;
  File? _file;
  bool _loading = true;
  String? _error;
  int _pages = 0;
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
    final pdf = _pdf;
    if (pdf != null) _disposePdf(pdf);
    super.dispose();
  }

  static void _disposePdf(PdfControllerPinch controller) {
    // Close the native document a moment later, once the viewer has released its page textures.
    unawaited(
      controller.document
          .then((doc) => Future<void>.delayed(const Duration(seconds: 1), doc.close))
          .catchError((Object _) {}),
    );
    controller.dispose();
  }

  Future<void> _load({bool forceRefresh = false}) async {
    final generation = ++_generation;
    final old = _pdf;
    setState(() {
      _pdf = null;
      _pages = 0;
      _loading = true;
      _error = null;
    });
    if (old != null) WidgetsBinding.instance.addPostFrameCallback((_) => _disposePdf(old));

    final access = ref.read(materialAccessServiceProvider);
    if (forceRefresh) access.invalidate(m.id);
    try {
      final file = await ref.read(materialDownloadsProvider.notifier).fetchForViewing(m);
      if (!mounted || generation != _generation) return;
      setState(() {
        _file = file;
        _pdf = PdfControllerPinch(document: PdfDocument.openFile(file.path));
        _loading = false;
      });
      // Refresh download permission for the Download/Share buttons (fails quietly when offline).
      unawaited(access.get(m.id).then((_) {
        if (mounted) setState(() {});
      }).catchError((Object _) {}));
    } on ApiException catch (e) {
      if (!mounted || generation != _generation) return;
      if (e.code == 'CANCELLED') {
        Navigator.of(context).maybePop();
        return;
      }
      setState(() {
        _loading = false;
        _error = e.message;
      });
    } catch (_) {
      if (!mounted || generation != _generation) return;
      setState(() {
        _loading = false;
        _error = context.tr('Something went wrong. Please try again.');
      });
    }
  }

  Future<void> _onDocumentError(Object error) async {
    // Damaged/incomplete file: delete it so "Try again" fetches a fresh copy.
    final file = _file;
    final offline = ref.read(materialDownloadsProvider).offlinePathFor(m);
    if (file != null) {
      if (offline != null && offline == file.path) {
        await ref.read(materialDownloadsProvider.notifier).remove(m);
      } else {
        try {
          if (await file.exists()) await file.delete();
        } on FileSystemException {
          // ignore
        }
      }
    }
    if (!mounted) return;
    setState(() => _error = context.tr('This PDF could not be opened. Please try again.'));
  }

  @override
  Widget build(BuildContext context) {
    final (downloaded, transfer) = ref.watch(
      materialDownloadsProvider.select((s) => (s.isDownloaded(m), s.transferFor(m))),
    );
    final access = ref.read(materialAccessServiceProvider).peek(m.id);
    final allowed = access?.canDownload ?? m.allowDownload;
    final ready = _pdf != null && _error == null;

    return Scaffold(
      appBar: AppBar(
        title: Text(m.title, maxLines: 1, overflow: TextOverflow.ellipsis),
        actions: [
          if (ready && allowed) ...[
            if (transfer != null && !transfer.toCache)
              const Padding(
                padding: EdgeInsets.symmetric(horizontal: 14),
                child: SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2.4)),
              )
            else if (downloaded)
              IconButton(
                tooltip: context.tr('Downloaded — tap to remove'),
                icon: const Icon(Icons.offline_pin_rounded, color: ClassDeskColors.emerald),
                onPressed: () => removeMaterialDownload(context, ref, m),
              )
            else
              IconButton(
                tooltip: context.tr('Download for offline'),
                icon: const Icon(Icons.download_for_offline_outlined),
                onPressed: () => downloadMaterial(context, ref, m),
              ),
            Builder(
              builder: (btnContext) => IconButton(
                tooltip: context.tr('Share'),
                icon: const Icon(Icons.share_rounded),
                onPressed: () => shareMaterial(context, ref, m, origin: shareOriginOf(btnContext)),
              ),
            ),
          ],
        ],
      ),
      body: _buildBody(context, transfer),
    );
  }

  Widget _buildBody(BuildContext context, MaterialTransfer? transfer) {
    final theme = Theme.of(context);
    if (_error != null) {
      return ErrorStateView(message: _error!, onRetry: () => _load(forceRefresh: true));
    }
    final pdf = _pdf;
    if (_loading || pdf == null) {
      return Center(
        child: Padding(
          padding: const EdgeInsets.all(32),
          child: FadeSlideIn(
            offset: const Offset(0, 10),
            duration: const Duration(milliseconds: 360),
            child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              const PopIn(
                from: 0.7,
                child: Icon(Icons.picture_as_pdf_rounded, size: 44, color: ClassDeskColors.rose),
              ),
              const SizedBox(height: 14),
              Text(context.tr('Opening PDF…'), style: theme.textTheme.titleMedium),
              const SizedBox(height: 16),
              if (transfer != null && transfer.toCache)
                ConstrainedBox(
                  constraints: const BoxConstraints(maxWidth: 320),
                  child: MaterialTransferBar(
                    transfer: transfer,
                    onCancel: () => ref.read(materialDownloadsProvider.notifier).cancel(m),
                  ),
                )
              else
                const SizedBox(width: 160, child: LinearProgressIndicator()),
            ],
          ),
          ),
        ),
      );
    }

    final isDark = theme.brightness == Brightness.dark;
    return Stack(
      children: [
        Positioned.fill(
          child: PdfViewPinch(
            controller: pdf,
            padding: 8,
            minScale: 1,
            maxScale: 6,
            backgroundDecoration: BoxDecoration(color: isDark ? ClassDeskColors.darkCanvas : ClassDeskColors.ink100),
            onDocumentLoaded: (doc) {
              if (mounted) setState(() => _pages = doc.pagesCount);
            },
            onDocumentError: _onDocumentError,
            builders: PdfViewPinchBuilders<DefaultBuilderOptions>(
              options: const DefaultBuilderOptions(loaderSwitchDuration: Duration(milliseconds: 250)),
              documentLoaderBuilder: (_) => const Center(child: CircularProgressIndicator()),
              pageLoaderBuilder: (_) => const Center(child: CircularProgressIndicator(strokeWidth: 2.4)),
              errorBuilder: (_, __) => const SizedBox.shrink(),
            ),
          ),
        ),
        if (_pages > 0)
          Positioned(
            left: 0,
            right: 0,
            bottom: 18,
            child: Center(
              // Page pill rises in once the page count is known; digits keep a steady width.
              child: FadeSlideIn(
                offset: const Offset(0, 10),
                duration: const Duration(milliseconds: 360),
                child: ValueListenableBuilder<int>(
                valueListenable: pdf.pageListenable,
                builder: (ctx, page, _) => Semantics(
                  label: ctx.tr('Page {page} of {total}', {'page': page, 'total': _pages}),
                  excludeSemantics: true,
                  child: Container(
                    padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 7),
                    decoration: BoxDecoration(
                      color: Colors.black.withValues(alpha: 0.72),
                      borderRadius: BorderRadius.circular(999),
                      boxShadow: const [BoxShadow(color: Color(0x33000000), blurRadius: 12, offset: Offset(0, 4))],
                    ),
                    child: Text(
                      '$page / $_pages',
                      style: const TextStyle(
                        color: Colors.white,
                        fontWeight: FontWeight.w700,
                        fontSize: 13,
                        fontFeatures: [FontFeature.tabularFigures()],
                      ),
                    ),
                  ),
                ),
              ),
              ),
            ),
          ),
      ],
    );
  }
}
