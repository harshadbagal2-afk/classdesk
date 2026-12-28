import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../app/i18n.dart';
import '../../core/models/student_models.dart';
import 'material_downloads.dart';
import 'material_types.dart';

/// Linear progress + "Downloading 45% · 12 MB of 245 MB" + cancel button.
class MaterialTransferBar extends StatelessWidget {
  const MaterialTransferBar({super.key, required this.transfer, required this.onCancel});

  final MaterialTransfer transfer;
  final VoidCallback onCancel;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final fraction = transfer.fraction;
    final done = formatFileSize(context, transfer.received);
    final String label;
    if (fraction != null) {
      final vars = {
        'percent': (fraction * 100).floor(),
        'done': done,
        'total': formatFileSize(context, transfer.total),
      };
      label = transfer.toCache
          ? context.tr('Loading {percent}% · {done} of {total}', vars)
          : context.tr('Downloading {percent}% · {done} of {total}', vars);
    } else {
      label = transfer.toCache
          ? context.tr('Loading · {done}', {'done': done})
          : context.tr('Downloading · {done}', {'done': done});
    }
    return Row(
      children: [
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            mainAxisSize: MainAxisSize.min,
            children: [
              ClipRRect(
                borderRadius: BorderRadius.circular(99),
                child: LinearProgressIndicator(value: fraction, minHeight: 6),
              ),
              const SizedBox(height: 5),
              Text(label, style: theme.textTheme.bodySmall, maxLines: 1, overflow: TextOverflow.ellipsis),
            ],
          ),
        ),
        const SizedBox(width: 4),
        IconButton(
          tooltip: context.tr('Cancel download'),
          visualDensity: VisualDensity.compact,
          icon: const Icon(Icons.close_rounded),
          onPressed: onCancel,
        ),
      ],
    );
  }
}

/// Full text of a text-only note, selectable, with a copy button.
Future<void> showTextNoteSheet(BuildContext context, StudyMaterialDto m) {
  return showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    showDragHandle: true,
    useSafeArea: true,
    builder: (ctx) {
      final theme = Theme.of(ctx);
      final text = (m.description ?? '').trim();
      return DraggableScrollableSheet(
        expand: false,
        initialChildSize: 0.65,
        minChildSize: 0.35,
        maxChildSize: 0.95,
        builder: (ctx, controller) => ListView(
          controller: controller,
          padding: const EdgeInsets.fromLTRB(20, 0, 20, 28),
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                MaterialTypeTile(material: m, size: 40),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(m.title, style: theme.textTheme.titleMedium),
                      const SizedBox(height: 2),
                      Text(
                        [m.subjectName, m.teacherName].where((s) => s.trim().isNotEmpty).join(' · '),
                        style: theme.textTheme.bodySmall,
                      ),
                    ],
                  ),
                ),
                IconButton(
                  tooltip: ctx.tr('Copy text'),
                  icon: const Icon(Icons.copy_rounded),
                  onPressed: text.isEmpty
                      ? null
                      : () async {
                          await Clipboard.setData(ClipboardData(text: text));
                          if (!ctx.mounted) return;
                          ScaffoldMessenger.of(ctx).showSnackBar(SnackBar(content: Text(ctx.tr('Copied'))));
                        },
                ),
              ],
            ),
            const Divider(height: 28),
            SelectableText(
              text.isEmpty ? ctx.tr('This note is empty.') : text,
              style: theme.textTheme.bodyLarge?.copyWith(height: 1.55),
            ),
          ],
        ),
      );
    },
  );
}
