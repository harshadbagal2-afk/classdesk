import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/teacher_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'teacher_providers.dart';

class TeacherExamsTab extends ConsumerWidget {
  const TeacherExamsTab({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(teacherExamsProvider);
    final t = ref.watch(termsProvider);

    return async.when(
      loading: () => const ListSkeleton(),
      error: (e, _) => ErrorStateView(
        message: e.toString(),
        onRetry: () => ref.invalidate(teacherExamsProvider),
      ),
      data: (exams) {
        if (exams.isEmpty) {
          return EmptyStateView(
            icon: Icons.quiz_outlined,
            title: context.tr('No exams in your {sections}', {'sections': t.sections}),
            message: context.tr(
              'Create exams on Admin Web (question bank builder) and review attempts, violations, and manual grading right here.',
            ),
          );
        }

        return RefreshIndicator(
          onRefresh: () async => ref.refresh(teacherExamsProvider.future),
          child: ListView.separated(
            padding: const EdgeInsets.all(16),
            itemCount: exams.length,
            separatorBuilder: (_, __) => const SizedBox(height: 12),
            itemBuilder: staggeredItems((ctx, i) {
              final ex = exams[i];
              final color = switch (ex.status.toLowerCase()) {
                'published' => ClassDeskColors.emerald,
                'pendingapproval' => ClassDeskColors.amber,
                'closed' => ClassDeskColors.lightMuted,
                _ => ClassDeskColors.indigoLight,
              };
              final facts = ctx.tr('{n} min · {marks} marks · {attempts} attempt(s)', {
                'n': ex.durationMinutes,
                'marks': ex.totalMarks.round(),
                'attempts': ex.attemptCount,
              });
              return Card(
                child: Padding(
                  padding: const EdgeInsets.all(15),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(
                        children: [
                          StatusPill(label: ex.subjectName, color: ClassDeskColors.violet),
                          const Spacer(),
                          // Draft / PendingApproval / Published / Closed from the API.
                          StatusPill(label: ctx.tr(ex.status), color: color),
                        ],
                      ),
                      const SizedBox(height: 8),
                      Text(ex.title, style: Theme.of(ctx).textTheme.titleMedium),
                      const SizedBox(height: 3),
                      Text(
                        '${ex.classRoomName} ${ex.sectionName} · $facts',
                        style: Theme.of(ctx).textTheme.bodySmall,
                      ),
                      const SizedBox(height: 12),
                      Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          OutlinedButton.icon(
                            onPressed: () => Navigator.of(ctx).push(
                              MaterialPageRoute<void>(
                                builder: (_) => _ExamAttemptsScreen(exam: ex),
                              ),
                            ),
                            icon: const Icon(Icons.rate_review_outlined, size: 17),
                            label: Text(ctx.tr('Attempts & Grade')),
                          ),
                          OutlinedButton.icon(
                            onPressed: () => Navigator.of(ctx).push(
                              MaterialPageRoute<void>(
                                builder: (_) => _ExamAnalyticsScreen(exam: ex),
                              ),
                            ),
                            icon: const Icon(Icons.analytics_outlined, size: 17),
                            label: Text(ctx.tr('Analytics')),
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
              );
            }),
          ),
        );
      },
    );
  }
}

class _ExamAttemptsScreen extends ConsumerStatefulWidget {
  const _ExamAttemptsScreen({required this.exam});

  final TeacherExamSummaryDto exam;

  @override
  ConsumerState<_ExamAttemptsScreen> createState() => _ExamAttemptsScreenState();
}

class _ExamAttemptsScreenState extends ConsumerState<_ExamAttemptsScreen> {
  List<ExamAttemptSummaryDto>? _items;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final list = await ref.read(apiClientProvider).getData<List<ExamAttemptSummaryDto>>(
            '/exams/${widget.exam.id}/attempts',
            parser: (json) => (json as List<dynamic>? ?? const [])
                .map((e) => ExamAttemptSummaryDto.fromJson(e as Map<String, dynamic>))
                .toList(),
          );
      if (mounted) setState(() => _items = list);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _grantReattempt(ExamAttemptSummaryDto a) async {
    try {
      await ref.read(apiClientProvider).postData<dynamic>(
            '/exams/${widget.exam.id}/grant-reattempt/${a.studentId}',
            parser: (json) => json,
          );
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.tr('Re-attempt granted to {name}.', {'name': a.studentName}))),
        );
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: Text('${widget.exam.title} · ${context.tr('Attempts')}')),
      body: _error != null
          ? ErrorStateView(message: _error!, onRetry: _load)
          : _items == null
              ? const ListSkeleton()
              : _items!.isEmpty
                  ? EmptyStateView(
                      icon: Icons.people_outline_rounded,
                      title: context.tr('No attempts yet'),
                      message: context.tr('Student attempts and live anti-cheat violations will appear here.'),
                    )
                  : ListView.separated(
                      padding: const EdgeInsets.all(16),
                      itemCount: _items!.length,
                      separatorBuilder: (_, __) => const SizedBox(height: 10),
                      itemBuilder: staggeredItems((ctx, i) {
                        final a = _items![i];
                        // a.status: InProgress / Submitted / AutoSubmitted / Graded from the API.
                        final alerts = ctx.tr('Alerts: {n}', {'n': a.violationCount});
                        final score = a.finalScore != null
                            ? ' · ${ctx.tr('Score: {score}', {'score': a.finalScore!.toStringAsFixed(1)})}'
                            : '';
                        return Card(
                          child: ListTile(
                            title: Text('${a.studentName} (#${a.attemptNumber})',
                                style: Theme.of(ctx).textTheme.titleMedium),
                            subtitle: Text(
                              '${ctx.tr(a.status)} · $alerts$score',
                            ),
                            trailing: Wrap(
                              spacing: 4,
                              children: [
                                if (a.violationCount > 0)
                                  StatusPill(label: '${a.violationCount}!', color: ClassDeskColors.rose),
                                IconButton(
                                  tooltip: ctx.tr('Grant Re-attempt'),
                                  onPressed: () => _grantReattempt(a),
                                  icon: const Icon(Icons.replay_rounded),
                                ),
                              ],
                            ),
                            onTap: () async {
                              await Navigator.of(ctx).push(
                                MaterialPageRoute<void>(
                                  builder: (_) => _ManualGradeScreen(attemptId: a.attemptId),
                                ),
                              );
                              _load();
                            },
                          ),
                        );
                      }),
                    ),
    );
  }
}

class _ManualGradeScreen extends ConsumerStatefulWidget {
  const _ManualGradeScreen({required this.attemptId});

  final String attemptId;

  @override
  ConsumerState<_ManualGradeScreen> createState() => _ManualGradeScreenState();
}

class _ManualGradeScreenState extends ConsumerState<_ManualGradeScreen> {
  AttemptReviewDto? _review;
  String? _error;
  bool _saving = false;
  final Map<String, TextEditingController> _markCtrls = {};
  final Map<String, TextEditingController> _commentCtrls = {};

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    for (final c in _markCtrls.values) {
      c.dispose();
    }
    for (final c in _commentCtrls.values) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final res = await ref.read(apiClientProvider).getData<AttemptReviewDto>(
            '/exams/attempts/${widget.attemptId}/review',
            parser: (json) => AttemptReviewDto.fromJson(json as Map<String, dynamic>),
          );
      for (final a in res.answers.where((x) => x.isSubjective)) {
        _markCtrls[a.examQuestionId] = TextEditingController(text: a.awardedMarks?.toString() ?? '0');
        _commentCtrls[a.examQuestionId] = TextEditingController(text: a.teacherComment ?? '');
      }
      if (mounted) setState(() => _review = res);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _saveGrades() async {
    final review = _review;
    if (review == null) return;
    setState(() => _saving = true);
    try {
      final grades = review.answers
          .where((a) => a.isSubjective)
          .map((a) => {
                'examQuestionId': a.examQuestionId,
                'awardedMarks': double.tryParse(_markCtrls[a.examQuestionId]?.text.trim() ?? '0') ?? 0,
                'teacherComment': _commentCtrls[a.examQuestionId]?.text.trim(),
              })
          .toList();

      await ref.read(apiClientProvider).postData<dynamic>(
            '/exams/attempts/${widget.attemptId}/grade',
            data: {'grades': grades},
            parser: (json) => json,
          );
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.tr('Grades saved & synced to Marks module!'))),
        );
        Navigator.of(context).pop();
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final r = _review;
    final t = ref.watch(termsProvider);
    return Scaffold(
      appBar: AppBar(title: Text(r?.summary.studentName ?? context.tr('Review Attempt'))),
      body: _error != null
          ? ErrorStateView(message: _error!, onRetry: _load)
          : r == null
              ? const ListSkeleton()
              : ListView(
                  padding: const EdgeInsets.all(16),
                  children: [
                    if (r.violations.isNotEmpty) ...[
                      Card(
                        color: ClassDeskColors.rose.withValues(alpha: 0.1),
                        child: Padding(
                          padding: const EdgeInsets.all(14),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(context.tr('Anti-Cheat Alerts ({n})', {'n': r.violations.length}),
                                  style: const TextStyle(color: ClassDeskColors.rose, fontWeight: FontWeight.w700)),
                              const SizedBox(height: 6),
                              // v.type: AppBackground / Screenshot / ScreenRecording / FocusLost from the API.
                              ...r.violations.map((v) => Text(
                                    '• ${context.tr(v.type)}${v.details != null ? ': ${v.details}' : ''}',
                                    style: const TextStyle(fontSize: 12.5),
                                  )),
                            ],
                          ),
                        ),
                      ),
                      const SizedBox(height: 14),
                    ],
                    ...r.answers.map((a) => Padding(
                          padding: const EdgeInsets.only(bottom: 12),
                          child: Card(
                            child: Padding(
                              padding: const EdgeInsets.all(15),
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Row(
                                    children: [
                                      // a.type: SingleChoice / MultipleChoice / TrueFalse / ShortAnswer / LongAnswer.
                                      StatusPill(label: context.tr(a.type), color: ClassDeskColors.violet),
                                      const Spacer(),
                                      Text(context.tr('Max {n}', {'n': a.maxMarks.toStringAsFixed(0)}),
                                          style: const TextStyle(fontWeight: FontWeight.w700)),
                                    ],
                                  ),
                                  const SizedBox(height: 8),
                                  Text(a.prompt, style: Theme.of(context).textTheme.titleMedium),
                                  const SizedBox(height: 6),
                                  if (a.isSubjective) ...[
                                    Text(
                                        context.tr('Student answer: {answer}', {
                                          'answer': a.textAnswer ?? context.tr('(blank)'),
                                        }),
                                        style: Theme.of(context).textTheme.bodySmall),
                                    const SizedBox(height: 10),
                                    TextField(
                                      controller: _markCtrls[a.examQuestionId],
                                      keyboardType: const TextInputType.numberWithOptions(decimal: true),
                                      decoration: InputDecoration(
                                        labelText: context.tr('Award Marks (0 – {max})', {
                                          'max': a.maxMarks.toStringAsFixed(0),
                                        }),
                                      ),
                                    ),
                                    const SizedBox(height: 8),
                                    TextField(
                                      controller: _commentCtrls[a.examQuestionId],
                                      decoration: InputDecoration(
                                        labelText: context.tr('{Teacher} Comment', {'Teacher': t.Teacher}),
                                      ),
                                    ),
                                  ] else
                                    Text(
                                      context.tr('Auto-scored: {n}', {
                                        'n': a.awardedMarks?.toStringAsFixed(1) ?? '0',
                                      }),
                                      style: const TextStyle(color: ClassDeskColors.emerald, fontWeight: FontWeight.w700),
                                    ),
                                ],
                              ),
                            ),
                          ),
                        )),
                    if (r.answers.any((a) => a.isSubjective))
                      FilledButton.icon(
                        onPressed: _saving ? null : _saveGrades,
                        icon: const Icon(Icons.save_rounded),
                        label: Text(_saving ? context.tr('Saving...') : context.tr('Save Manual Grades')),
                      ),
                  ],
                ),
    );
  }
}

class _ExamAnalyticsScreen extends ConsumerWidget {
  const _ExamAnalyticsScreen({required this.exam});

  final TeacherExamSummaryDto exam;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final future = ref.read(apiClientProvider).getData<ExamAnalyticsDto>(
          '/exams/${exam.id}/analytics',
          parser: (json) => ExamAnalyticsDto.fromJson(json as Map<String, dynamic>),
        );

    return Scaffold(
      appBar: AppBar(title: Text('${exam.title} · ${context.tr('Analytics')}')),
      body: FutureBuilder<ExamAnalyticsDto>(
        future: future,
        builder: (ctx, snap) {
          if (snap.connectionState == ConnectionState.waiting) {
            return const ListSkeleton();
          }
          if (snap.hasError) {
            return ErrorStateView(message: snap.error.toString(), onRetry: () {});
          }
          final data = snap.data!;
          return ListView(
            padding: const EdgeInsets.all(16),
            children: [
              IntrinsicHeight(
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Expanded(
                      child: KpiMetricCard(
                        label: ctx.tr('Average'),
                        value: data.averageScore.toStringAsFixed(1),
                        icon: Icons.bar_chart_rounded,
                        accentColor: ClassDeskColors.indigoLight,
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: KpiMetricCard(
                        label: ctx.tr('Pass Rate'),
                        value: '${data.passPercentage.toStringAsFixed(0)}%',
                        icon: Icons.check_circle_outline_rounded,
                        accentColor: ClassDeskColors.emerald,
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 10),
              IntrinsicHeight(
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Expanded(
                      child: KpiMetricCard(
                        label: ctx.tr('Highest'),
                        value: data.highestScore.toStringAsFixed(1),
                        icon: Icons.trending_up_rounded,
                        accentColor: ClassDeskColors.cyan,
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: KpiMetricCard(
                        label: ctx.tr('Lowest'),
                        value: data.lowestScore.toStringAsFixed(1),
                        icon: Icons.trending_down_rounded,
                        accentColor: ClassDeskColors.amber,
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 18),
              SectionHeader(title: ctx.tr('Question Accuracy')),
              const SizedBox(height: 10),
              ...data.questionStats.map((qs) => Padding(
                    padding: const EdgeInsets.only(bottom: 10),
                    child: Card(
                      child: Padding(
                        padding: const EdgeInsets.all(14),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(qs.prompt, style: Theme.of(ctx).textTheme.titleMedium),
                            const SizedBox(height: 6),
                            ClipRRect(
                              borderRadius: BorderRadius.circular(999),
                              child: LinearProgressIndicator(
                                value: (qs.correctPercent / 100).clamp(0.0, 1.0),
                                minHeight: 8,
                                color: ClassDeskColors.emerald,
                              ),
                            ),
                            const SizedBox(height: 4),
                            Text(
                              ctx.tr('{pct}% correct ({correct}/{answered})', {
                                'pct': qs.correctPercent.toStringAsFixed(1),
                                'correct': qs.correctCount,
                                'answered': qs.answeredCount,
                              }),
                              style: Theme.of(ctx).textTheme.bodySmall,
                            ),
                          ],
                        ),
                      ),
                    ),
                  )),
            ],
          );
        },
      ),
    );
  }
}
