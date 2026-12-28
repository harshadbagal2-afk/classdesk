import 'dart:async';
import 'dart:typed_data';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/exam_models.dart';
import '../../core/network/api_client.dart';
import '../../core/security/exam_security.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import 'exam_offline_queue.dart';

class ExamRunnerScreen extends ConsumerStatefulWidget {
  const ExamRunnerScreen({super.key, required this.examId, required this.examTitle});

  final String examId;
  final String examTitle;

  @override
  ConsumerState<ExamRunnerScreen> createState() => _ExamRunnerScreenState();
}

class _ExamRunnerScreenState extends ConsumerState<ExamRunnerScreen>
    with WidgetsBindingObserver {
  StartExamResponse? _session;
  String? _loadError;
  bool _loading = true;

  final Map<String, DraftAnswer> _answers = {};
  final Map<String, DraftAnswer> _pendingOffline = {};
  final Map<String, TextEditingController> _textControllers = {};
  final Map<String, Uint8List?> _questionImages = {};

  int _currentIndex = 0;
  Duration _serverClockOffset = Duration.zero;
  int _remainingSeconds = 0;
  int _violationCount = 0;
  int _maxViolations = 3;

  bool _syncing = false;
  bool _submitting = false;
  bool _finished = false;
  AttemptSubmitResultDto? _submitResult;
  DateTime? _lastLifecycleViolation;

  Timer? _tickTimer;
  Timer? _syncTimer;
  Timer? _textSaveDebounce;
  StreamSubscription<String>? _captureSub;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    ExamSecurity.enableSecureScreen();
    _captureSub = ExamSecurity.captureViolations.listen((type) {
      if (!_finished && !_submitting && _session != null) {
        _reportViolation(
          type == 'ScreenRecording' ? 'ScreenRecording' : 'Screenshot',
          'Capture detected by OS',
        );
      }
    });
    _startOrResume();
  }

  @override
  void dispose() {
    _tickTimer?.cancel();
    _syncTimer?.cancel();
    _textSaveDebounce?.cancel();
    _captureSub?.cancel();
    for (final c in _textControllers.values) {
      c.dispose();
    }
    WidgetsBinding.instance.removeObserver(this);
    ExamSecurity.disableSecureScreen();
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (_finished || _submitting || _session == null) return;
    if (state == AppLifecycleState.paused) {
      final now = DateTime.now();
      if (_lastLifecycleViolation != null &&
          now.difference(_lastLifecycleViolation!).inSeconds < 2) {
        return;
      }
      _lastLifecycleViolation = now;
      _reportViolation('AppBackground', 'App moved to background during exam');
    } else if (state == AppLifecycleState.resumed) {
      _recomputeRemaining();
      _flushOfflineQueue();
    }
  }

  Future<void> _startOrResume() async {
    setState(() {
      _loading = true;
      _loadError = null;
    });

    try {
      final session = await ref.read(apiClientProvider).postData<StartExamResponse>(
            '/exams/${widget.examId}/start',
            parser: (json) => StartExamResponse.fromJson(json as Map<String, dynamic>),
          );

      // Compute server clock offset so device clock tampering cannot cheat timer.
      _serverClockOffset = session.serverNowUtc.difference(DateTime.now().toUtc());

      _answers.clear();
      for (final q in session.questions) {
        _answers[q.examQuestionId] = DraftAnswer(
          examQuestionId: q.examQuestionId,
          selectedOptionIds: List<String>.from(q.savedSelectedOptionIds),
          textAnswer: q.savedTextAnswer,
          markedForReview: q.markedForReview,
        );
      }

      // Restore any unsynced answers written locally before an app crash / drop.
      final queued = await ExamOfflineQueue.loadPending(session.attemptId);
      _pendingOffline
        ..clear()
        ..addAll(queued);
      for (final entry in queued.entries) {
        _answers[entry.key] = entry.value;
      }

      for (final q in session.questions.where((x) => !x.isObjective)) {
        _textControllers[q.examQuestionId] = TextEditingController(
          text: _answers[q.examQuestionId]?.textAnswer ?? '',
        );
      }

      if (!mounted) return;
      setState(() {
        _session = session;
        _violationCount = session.violationCount;
        _maxViolations = session.maxViolationsBeforeAutoSubmit;
        _loading = false;
      });

      _recomputeRemaining();
      _tickTimer?.cancel();
      _tickTimer = Timer.periodic(const Duration(seconds: 1), (_) => _recomputeRemaining());

      _syncTimer?.cancel();
      _syncTimer = Timer.periodic(const Duration(seconds: 12), (_) {
        if (_pendingOffline.isNotEmpty) _flushOfflineQueue();
      });

      if (_pendingOffline.isNotEmpty) {
        _flushOfflineQueue();
      }
      _loadCurrentQuestionImage();

      if (session.resumed && mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.tr('Attempt resumed with your saved answers and remaining server time.'))),
        );
      }
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          _loading = false;
          _loadError = e.message;
        });
      }
    } catch (_) {
      if (mounted) {
        setState(() {
          _loading = false;
          _loadError = context.tr('Could not start exam. Please check your internet connection and retry.');
        });
      }
    }
  }

  void _recomputeRemaining() {
    final session = _session;
    if (session == null || _finished) return;
    final serverNow = DateTime.now().toUtc().add(_serverClockOffset);
    final diff = session.serverDeadlineAtUtc.difference(serverNow).inSeconds;
    final next = diff < 0 ? 0 : diff;
    if (mounted && next != _remainingSeconds) {
      setState(() => _remainingSeconds = next);
    }
    if (next == 0 && !_submitting && !_finished) {
      _submitExam(autoReason: context.tr('Time expired — your exam was auto-submitted.'));
    }
  }

  Future<void> _loadCurrentQuestionImage() async {
    final session = _session;
    if (session == null || session.questions.isEmpty) return;
    final q = session.questions[_currentIndex];
    final attId = q.imageAttachmentId;
    if (attId == null || _questionImages.containsKey(attId)) return;

    try {
      final bytes = await ref.read(apiClientProvider).downloadBytes('/homework/attachments/$attId');
      if (mounted) setState(() => _questionImages[attId] = bytes);
    } catch (_) {
      if (mounted) setState(() => _questionImages[attId] = null);
    }
  }

  Future<void> _saveAnswer(DraftAnswer updated) async {
    final session = _session;
    if (session == null || _finished) return;

    setState(() {
      _answers[updated.examQuestionId] = updated;
      _pendingOffline[updated.examQuestionId] = updated;
    });
    await ExamOfflineQueue.savePending(session.attemptId, _pendingOffline);

    try {
      await ref.read(apiClientProvider).postData<dynamic>(
            '/exams/attempts/${session.attemptId}/answer',
            data: updated.toJson(),
            parser: (json) => json,
          );
      if (mounted) {
        setState(() => _pendingOffline.remove(updated.examQuestionId));
      }
      await ExamOfflineQueue.savePending(session.attemptId, _pendingOffline);
    } on ApiException catch (e) {
      if (e.code == 'EXAM_TIME_EXPIRED' && !_finished) {
        await _handleExpiredFromServer(e.message);
      }
      // Otherwise keep safely inside `_pendingOffline` until network returns.
    } catch (_) {}
  }

  Future<void> _flushOfflineQueue() async {
    final session = _session;
    if (session == null || _pendingOffline.isEmpty || _syncing || _finished) return;

    setState(() => _syncing = true);
    try {
      final batch = _pendingOffline.values.map((a) => a.toJson()).toList();
      final sentKeys = _pendingOffline.keys.toList();
      await ref.read(apiClientProvider).postData<dynamic>(
            '/exams/attempts/${session.attemptId}/sync',
            data: {'answers': batch},
            parser: (json) => json,
          );
      if (mounted) {
        setState(() {
          for (final k in sentKeys) {
            _pendingOffline.remove(k);
          }
        });
      }
      await ExamOfflineQueue.savePending(session.attemptId, _pendingOffline);
    } on ApiException catch (e) {
      if (e.code == 'EXAM_TIME_EXPIRED' && !_finished) {
        await _handleExpiredFromServer(e.message);
      }
    } catch (_) {} finally {
      if (mounted) setState(() => _syncing = false);
    }
  }

  Future<void> _reportViolation(String type, String details) async {
    final session = _session;
    if (session == null || _finished) return;
    try {
      final res = await ref.read(apiClientProvider).postData<LogViolationResponse>(
            '/exams/attempts/${session.attemptId}/violation',
            data: {'type': type, 'details': details},
            parser: (json) => LogViolationResponse.fromJson(json as Map<String, dynamic>),
          );
      if (!mounted) return;
      setState(() {
        _violationCount = res.violationCount;
        _maxViolations = res.maxAllowed;
      });
      if (res.autoSubmitted) {
        final notice = context.tr(
          'Maximum anti-cheat violations reached ({count}/{max}). Exam was auto-submitted.',
          {'count': res.violationCount, 'max': res.maxAllowed},
        );
        await ExamOfflineQueue.clear(session.attemptId);
        _finishWithNotice(notice);
      } else {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            backgroundColor: ClassDeskColors.rose,
            content: Text(
              context.tr(
                'Warning: {type} logged ({count}/{max}). Exam auto-submits at {max}.',
                {'type': context.tr(type), 'count': res.violationCount, 'max': res.maxAllowed},
              ),
            ),
          ),
        );
      }
    } catch (_) {}
  }

  Future<void> _handleExpiredFromServer(String message) async {
    final session = _session;
    if (session != null) await ExamOfflineQueue.clear(session.attemptId);
    _finishWithNotice(message);
  }

  void _finishWithNotice(String message) {
    _tickTimer?.cancel();
    _syncTimer?.cancel();
    if (!mounted) return;
    setState(() {
      _finished = true;
      _submitting = false;
      _loadError = message;
    });
  }

  Future<void> _confirmAndSubmit() async {
    final session = _session;
    if (session == null || _submitting) return;
    final answered = session.questions.where((q) => _answers[q.examQuestionId]?.hasAnswer == true).length;
    final review = session.questions.where((q) => _answers[q.examQuestionId]?.markedForReview == true).length;
    final unanswered = session.questions.length - answered;

    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(ctx.tr('Submit Exam?')),
        content: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(ctx.tr('Answered: {answered} / {total}', {'answered': answered, 'total': session.questions.length})),
            Text(ctx.tr('Unanswered: {n}', {'n': unanswered})),
            Text(ctx.tr('Marked for review: {n}', {'n': review})),
            if (_pendingOffline.isNotEmpty) ...[
              const SizedBox(height: 8),
              Text(
                ctx.tr('{n} offline answer(s) will be synced before final submission.', {'n': _pendingOffline.length}),
                style: const TextStyle(color: ClassDeskColors.amber, fontSize: 12.5),
              ),
            ],
            const SizedBox(height: 10),
            Text(ctx.tr('Once submitted, you cannot change your answers.')),
          ],
        ),
        actions: [
          TextButton(onPressed: () => Navigator.of(ctx).pop(false), child: Text(ctx.tr('Keep Reviewing'))),
          FilledButton(onPressed: () => Navigator.of(ctx).pop(true), child: Text(ctx.tr('Submit Now'))),
        ],
      ),
    );
    if (confirmed == true) {
      await _submitExam();
    }
  }

  Future<void> _submitExam({String? autoReason}) async {
    final session = _session;
    if (session == null || _submitting || _finished) return;

    setState(() => _submitting = true);
    await _flushOfflineQueue();

    try {
      final res = await ref.read(apiClientProvider).postData<AttemptSubmitResultDto>(
            '/exams/attempts/${session.attemptId}/submit',
            parser: (json) => AttemptSubmitResultDto.fromJson(json as Map<String, dynamic>),
          );
      await ExamOfflineQueue.clear(session.attemptId);
      _tickTimer?.cancel();
      _syncTimer?.cancel();
      if (!mounted) return;
      setState(() {
        _submitResult = res;
        _finished = true;
        _submitting = false;
      });
      if (autoReason != null) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(autoReason)));
      }
    } on ApiException catch (e) {
      if (e.code == 'EXAM_TIME_EXPIRED' || e.code == 'ATTEMPT_ALREADY_CLOSED') {
        await _handleExpiredFromServer(e.message);
      } else if (mounted) {
        setState(() => _submitting = false);
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
      }
    }
  }

  void _openPalette() {
    final session = _session;
    if (session == null) return;
    showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      builder: (ctx) => SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(20, 4, 20, 20),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(ctx.tr('Question Palette'), style: Theme.of(ctx).textTheme.titleLarge),
              const SizedBox(height: 10),
              Wrap(
                spacing: 8,
                runSpacing: 6,
                children: [
                  StatusPill(label: ctx.tr('Answered'), color: ClassDeskColors.emerald),
                  StatusPill(label: ctx.tr('Review'), color: ClassDeskColors.amber),
                  StatusPill(label: ctx.tr('Unanswered'), color: ClassDeskColors.lightMuted),
                ],
              ),
              const SizedBox(height: 14),
              GridView.builder(
                shrinkWrap: true,
                gridDelegate: const SliverGridDelegateWithFixedCrossAxisCount(
                  crossAxisCount: 6,
                  crossAxisSpacing: 8,
                  mainAxisSpacing: 8,
                ),
                itemCount: session.questions.length,
                itemBuilder: (_, idx) {
                  final q = session.questions[idx];
                  final ans = _answers[q.examQuestionId];
                  final isCurrent = idx == _currentIndex;
                  final color = ans?.markedForReview == true
                      ? ClassDeskColors.amber
                      : ans?.hasAnswer == true
                          ? ClassDeskColors.emerald
                          : ClassDeskColors.lightMuted;
                  return InkWell(
                    borderRadius: BorderRadius.circular(10),
                    onTap: () {
                      Navigator.of(ctx).pop();
                      setState(() => _currentIndex = idx);
                      _loadCurrentQuestionImage();
                    },
                    child: Container(
                      alignment: Alignment.center,
                      decoration: BoxDecoration(
                        color: color.withValues(alpha: 0.18),
                        borderRadius: BorderRadius.circular(10),
                        border: Border.all(
                          color: isCurrent ? ClassDeskColors.indigoLight : color.withValues(alpha: 0.6),
                          width: isCurrent ? 2.2 : 1,
                        ),
                      ),
                      child: Text(
                        '${idx + 1}',
                        style: TextStyle(fontWeight: FontWeight.w700, color: color),
                      ),
                    ),
                  );
                },
              ),
            ],
          ),
        ),
      ),
    );
  }

  /// API question type (e.g. `SingleChoice`) as a readable, translated label.
  String _questionTypeLabel(String type) => switch (type) {
        'SingleChoice' => context.tr('Single Choice'),
        'MultipleChoice' => context.tr('Multiple Choice'),
        'TrueFalse' => context.tr('True False'),
        'ShortAnswer' => context.tr('Short Answer'),
        'LongAnswer' => context.tr('Long Answer'),
        _ => type.replaceAllMapped(RegExp(r'([A-Z])'), (m) => ' ${m[1]}').trim(),
      };

  String _formatTimer(int totalSeconds) {
    final h = totalSeconds ~/ 3600;
    final m = (totalSeconds % 3600) ~/ 60;
    final s = totalSeconds % 60;
    String pad(int n) => n.toString().padLeft(2, '0');
    return h > 0 ? '${pad(h)}:${pad(m)}:${pad(s)}' : '${pad(m)}:${pad(s)}';
  }

  Future<bool> _confirmLeaveExam() async {
    if (_finished) return true;
    final leave = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(ctx.tr('Pause & Leave Exam?')),
        content: Text(
          ctx.tr('Your server timer keeps running while you are away. You can resume later with your saved answers before the deadline.'),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.of(ctx).pop(false), child: Text(ctx.tr('Stay'))),
          // 'Leave' alone is already used app-wide for leave of absence (अवकाश / रजा).
          FilledButton(onPressed: () => Navigator.of(ctx).pop(true), child: Text(ctx.tr('Leave Exam'))),
        ],
      ),
    );
    return leave == true;
  }

  @override
  Widget build(BuildContext context) {
    if (_loading) {
      return Scaffold(
        appBar: AppBar(title: Text(widget.examTitle)),
        body: const Center(child: CircularProgressIndicator()),
      );
    }

    if (_finished && _submitResult != null) {
      return _ExamSubmittedView(result: _submitResult!, examTitle: widget.examTitle);
    }

    if ((_loadError != null && _session == null) || (_finished && _submitResult == null)) {
      return Scaffold(
        appBar: AppBar(title: Text(widget.examTitle)),
        body: Center(
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                Icon(
                  _finished ? Icons.check_circle_outline_rounded : Icons.lock_clock_rounded,
                  size: 52,
                  color: _finished ? ClassDeskColors.emerald : ClassDeskColors.rose,
                ),
                const SizedBox(height: 14),
                Text(
                  _finished ? context.tr('Exam Closed') : context.tr('Cannot Open Exam'),
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                const SizedBox(height: 8),
                Text(
                  _loadError ?? context.tr('This attempt is no longer active.'),
                  textAlign: TextAlign.center,
                  style: Theme.of(context).textTheme.bodySmall,
                ),
                const SizedBox(height: 20),
                FilledButton(
                  onPressed: () => Navigator.of(context).pop(true),
                  child: Text(context.tr('Back to Exams')),
                ),
              ],
            ),
          ),
        ),
      );
    }

    final session = _session!;
    final q = session.questions[_currentIndex];
    final ans = _answers[q.examQuestionId] ??
        DraftAnswer(
          examQuestionId: q.examQuestionId,
          selectedOptionIds: const [],
          markedForReview: false,
        );
    final timerColor = _remainingSeconds < 60
        ? ClassDeskColors.rose
        : _remainingSeconds < 300
            ? ClassDeskColors.amber
            : ClassDeskColors.emerald;
    final imgBytes = q.imageAttachmentId != null ? _questionImages[q.imageAttachmentId!] : null;

    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) async {
        if (didPop) return;
        final ok = await _confirmLeaveExam();
        if (ok && context.mounted) Navigator.of(context).pop(false);
      },
      child: Scaffold(
        appBar: AppBar(
          leading: IconButton(
            icon: const Icon(Icons.close_rounded),
            onPressed: () async {
              final ok = await _confirmLeaveExam();
              if (ok && context.mounted) Navigator.of(context).pop(false);
            },
          ),
          title: Text(
            context.tr('Q{n} / {total}', {'n': _currentIndex + 1, 'total': session.questions.length}),
            style: Theme.of(context).textTheme.titleMedium,
          ),
          actions: [
            // Timer pill: colour eases between calm → amber → rose; a live dot pulses in the last minute.
            AnimatedContainer(
              duration: const Duration(milliseconds: 400),
              curve: Motion.enter,
              margin: const EdgeInsets.symmetric(vertical: 10, horizontal: 6),
              padding: const EdgeInsets.symmetric(horizontal: 10),
              alignment: Alignment.center,
              decoration: BoxDecoration(
                color: timerColor.withValues(alpha: 0.16),
                borderRadius: BorderRadius.circular(999),
                border: Border.all(color: timerColor.withValues(alpha: 0.5)),
              ),
              child: Row(
                children: [
                  SizedBox(
                    width: 15,
                    height: 15,
                    child: _remainingSeconds < 60
                        ? Center(child: PulseDot(color: timerColor, size: 7))
                        : Icon(Icons.timer_outlined, size: 15, color: timerColor),
                  ),
                  const SizedBox(width: 4),
                  Text(
                    _formatTimer(_remainingSeconds),
                    style: TextStyle(
                      color: timerColor,
                      fontWeight: FontWeight.w700,
                      fontSize: 13,
                      fontFeatures: const [FontFeature.tabularFigures()],
                    ),
                  ),
                ],
              ),
            ),
            IconButton(
              tooltip: context.tr('Question Palette'),
              onPressed: _openPalette,
              icon: const Icon(Icons.grid_view_rounded),
            ),
          ],
        ),
        body: Column(
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 4, 16, 6),
              child: Row(
                children: [
                  StatusPill(
                    label: (q.marks == 1
                            ? context.tr('{n} mark', {'n': q.marks.toStringAsFixed(0)})
                            : context.tr('{n} marks', {'n': q.marks.toStringAsFixed(0)})) +
                        (q.negativeMarks > 0 ? ' · -${q.negativeMarks}' : ''),
                    color: ClassDeskColors.indigoLight,
                  ),
                  const SizedBox(width: 8),
                  if (_violationCount > 0)
                    StatusPill(
                      label: context.tr('Alerts {count}/{max}', {'count': _violationCount, 'max': _maxViolations}),
                      color: ClassDeskColors.rose,
                    ),
                  const Spacer(),
                  InkWell(
                    onTap: _pendingOffline.isNotEmpty ? _flushOfflineQueue : null,
                    borderRadius: BorderRadius.circular(999),
                    child: StatusPill(
                      label: _syncing
                          ? context.tr('Syncing...')
                          : _pendingOffline.isNotEmpty
                              ? context.tr('{n} offline · Sync', {'n': _pendingOffline.length})
                              : context.tr('Saved'),
                      color: _pendingOffline.isNotEmpty ? ClassDeskColors.amber : ClassDeskColors.emerald,
                    ),
                  ),
                ],
              ),
            ),
            Expanded(
              child: SingleChildScrollView(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 20),
                // Question changes glide in from the side they come from (visual only).
                child: ReplayEntrance(
                  trigger: _currentIndex,
                  child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Card(
                      child: Padding(
                        padding: const EdgeInsets.all(18),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              _questionTypeLabel(q.type),
                              style: Theme.of(context).textTheme.bodySmall?.copyWith(fontWeight: FontWeight.w600),
                            ),
                            const SizedBox(height: 8),
                            Text(q.prompt, style: Theme.of(context).textTheme.titleLarge?.copyWith(height: 1.35)),
                            if (imgBytes != null) ...[
                              const SizedBox(height: 14),
                              ClipRRect(
                                borderRadius: BorderRadius.circular(12),
                                child: Image.memory(imgBytes, fit: BoxFit.contain),
                              ),
                            ],
                          ],
                        ),
                      ),
                    ),
                    const SizedBox(height: 16),
                    if (q.isObjective)
                      ...q.options.map((opt) {
                        final selected = ans.selectedOptionIds.contains(opt.id);
                        final surface = Theme.of(context).colorScheme.surface;
                        return Padding(
                          padding: const EdgeInsets.only(bottom: 10),
                          child: PressableScale(
                            scale: 0.98,
                            // Selection eases in: tint, border and a soft glow.
                            child: AnimatedContainer(
                            duration: Motion.ui,
                            curve: Motion.enter,
                            decoration: BoxDecoration(
                              color: selected
                                  ? Color.alphaBlend(ClassDeskColors.indigo.withValues(alpha: 0.14), surface)
                                  : surface,
                              borderRadius: BorderRadius.circular(16),
                              border: Border.all(
                                color: selected ? ClassDeskColors.indigoLight : Theme.of(context).dividerColor,
                                width: selected ? 1.8 : 1,
                              ),
                              boxShadow: selected
                                  ? ClassDeskShadows.glow(ClassDeskColors.indigoLight, strength: 0.6)
                                  : ClassDeskShadows.soft(Theme.of(context).brightness == Brightness.dark),
                            ),
                            child: Material(
                            type: MaterialType.transparency,
                            shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
                            clipBehavior: Clip.antiAlias,
                            child: ListTile(
                              onTap: () {
                                Motion.selectionHaptic();
                                List<String> next;
                                if (q.type == 'MultipleChoice') {
                                  next = List<String>.from(ans.selectedOptionIds);
                                  if (selected) {
                                    next.remove(opt.id);
                                  } else {
                                    next.add(opt.id);
                                  }
                                } else {
                                  next = [opt.id];
                                }
                                _saveAnswer(ans.copyWith(selectedOptionIds: next));
                              },
                              leading: AnimatedSwitcher(
                                duration: Motion.ui,
                                switchInCurve: Motion.pop,
                                transitionBuilder: (child, animation) => ScaleTransition(scale: animation, child: child),
                                child: Icon(
                                  q.type == 'MultipleChoice'
                                      ? (selected ? Icons.check_box_rounded : Icons.check_box_outline_blank_rounded)
                                      : (selected ? Icons.radio_button_checked_rounded : Icons.radio_button_off_rounded),
                                  key: ValueKey(selected),
                                  color: selected ? ClassDeskColors.indigoLight : null,
                                ),
                              ),
                              title: Text(opt.text, style: const TextStyle(fontSize: 14.5)),
                            ),
                            ),
                            ),
                          ),
                        );
                      })
                    else
                      TextField(
                        controller: _textControllers[q.examQuestionId],
                        maxLines: q.type == 'LongAnswer' ? 10 : 4,
                        decoration: InputDecoration(
                          labelText: context.tr('Your Answer'),
                          hintText: context.tr('Type your answer here. It auto-saves securely.'),
                          alignLabelWithHint: true,
                        ),
                        onChanged: (text) {
                          final updated = ans.copyWith(textAnswer: text);
                          _answers[q.examQuestionId] = updated;
                          _pendingOffline[q.examQuestionId] = updated;
                          ExamOfflineQueue.savePending(session.attemptId, _pendingOffline);
                          _textSaveDebounce?.cancel();
                          _textSaveDebounce = Timer(
                            const Duration(milliseconds: 650),
                            () => _saveAnswer(updated),
                          );
                        },
                      ),
                    const SizedBox(height: 12),
                    Align(
                      alignment: Alignment.centerLeft,
                      child: FilterChip(
                        selected: ans.markedForReview,
                        avatar: const Icon(Icons.flag_outlined, size: 17),
                        label: Text(context.tr('Mark for Review')),
                        selectedColor: ClassDeskColors.amber.withValues(alpha: 0.24),
                        onSelected: (v) {
                          Motion.selectionHaptic();
                          _saveAnswer(ans.copyWith(markedForReview: v));
                        },
                      ),
                    ),
                  ],
                ),
                ),
              ),
            ),
            Container(
              padding: const EdgeInsets.fromLTRB(16, 10, 16, 16),
              decoration: BoxDecoration(
                color: Theme.of(context).colorScheme.surface,
                border: Border(top: BorderSide(color: Theme.of(context).dividerColor)),
              ),
              child: SafeArea(
                top: false,
                child: Row(
                  children: [
                    Expanded(
                      child: PressableScale(
                        enabled: _currentIndex > 0,
                        scale: 0.97,
                        child: OutlinedButton.icon(
                          onPressed: _currentIndex > 0
                              ? () {
                                  setState(() => _currentIndex--);
                                  _loadCurrentQuestionImage();
                                }
                              : null,
                          icon: const Icon(Icons.chevron_left_rounded),
                          label: Text(context.tr('Prev')),
                        ),
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: PressableScale(
                        scale: 0.97,
                        child: _currentIndex < session.questions.length - 1
                          ? FilledButton.icon(
                              onPressed: () {
                                setState(() => _currentIndex++);
                                _loadCurrentQuestionImage();
                              },
                              icon: const Icon(Icons.chevron_right_rounded),
                              label: Text(context.tr('Next')),
                            )
                          : FilledButton.icon(
                              style: FilledButton.styleFrom(backgroundColor: ClassDeskColors.emerald),
                              onPressed: _submitting ? null : _confirmAndSubmit,
                              icon: const Icon(Icons.send_rounded, size: 18),
                              label: Text(_submitting ? context.tr('Submitting...') : context.tr('Submit')),
                            ),
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _ExamSubmittedView extends ConsumerWidget {
  const _ExamSubmittedView({required this.result, required this.examTitle});

  final AttemptSubmitResultDto result;
  final String examTitle;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final t = ref.watch(termsProvider);
    return Scaffold(
      body: SafeArea(
        child: Center(
          child: Padding(
            padding: const EdgeInsets.all(28),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              // Calm celebration: the tick pops, then the score and actions settle in.
              children: staggered(
                [
                PopIn(
                  from: 0.6,
                  duration: const Duration(milliseconds: 600),
                  child: Container(
                    width: 78,
                    height: 78,
                    decoration: BoxDecoration(
                      color: ClassDeskColors.emerald.withValues(alpha: 0.16),
                      borderRadius: BorderRadius.circular(24),
                      boxShadow: ClassDeskShadows.glow(ClassDeskColors.emerald, strength: 0.6),
                    ),
                    child: const Icon(Icons.task_alt_rounded, size: 44, color: ClassDeskColors.emerald),
                  ),
                ),
                const SizedBox(height: 18),
                Text(context.tr('Exam Submitted!'), style: Theme.of(context).textTheme.headlineMedium),
                const SizedBox(height: 6),
                Text(examTitle, style: Theme.of(context).textTheme.titleMedium),
                const SizedBox(height: 16),
                Card(
                  child: Padding(
                    padding: const EdgeInsets.all(18),
                    child: Column(
                      children: [
                        Text(
                          result.awaitingManualGrading
                              ? context.tr('Objective Score: {score}', {'score': result.autoScore.toStringAsFixed(1)})
                              : '${(result.finalScore ?? result.autoScore).toStringAsFixed(1)} / ${result.totalMarks.toStringAsFixed(0)}',
                          style: Theme.of(context).textTheme.headlineSmall?.copyWith(color: ClassDeskColors.indigoLight),
                        ),
                        const SizedBox(height: 6),
                        Text(
                          result.awaitingManualGrading
                              ? context.tr(
                                  'Short/long answers will be evaluated by your {teacher}. Your final score will sync automatically to Results.',
                                  {'teacher': t.teacher},
                                )
                              : context.tr('Your final result has been published to the Marks module.'),
                          textAlign: TextAlign.center,
                          style: Theme.of(context).textTheme.bodySmall,
                        ),
                      ],
                    ),
                  ),
                ),
                const SizedBox(height: 22),
                PressableScale(
                  scale: 0.97,
                  child: FilledButton(
                    onPressed: () => Navigator.of(context).pop(true),
                    child: Text(context.tr('Back to Exams')),
                  ),
                ),
                ],
                offset: const Offset(0, 12),
                step: const Duration(milliseconds: 70),
              ),
            ),
          ),
        ),
      ),
    );
  }
}
