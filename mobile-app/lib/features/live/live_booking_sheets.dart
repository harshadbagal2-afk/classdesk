// Booking a parent meeting or an online class, and cancelling one (teachers and admins).
// Same rules and wording as the website's dialogs (admin-web/src/features/live/LiveSessionsPage.tsx).
import 'dart:async';

// Same Material import as the app (moving to package:material_ui is a separate, app-wide change).
// ignore: deprecated_member_use
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/live_models.dart';
import '../../core/network/api_client.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import 'live_labels.dart';
import 'live_providers.dart';

const _meetingLengths = [15, 20, 30, 45, 60];
const _classLengths = [30, 40, 45, 60, 90];

/// Bookings can be made up to this far ahead (the server's rule).
const _maxDaysAhead = 120;

/// The next quarter hour, at least 30 minutes from now.
DateTime liveNextSlot([DateTime? now]) {
  final d = (now ?? DateTime.now()).add(const Duration(minutes: 30));
  final minutes = ((d.minute + 14) ~/ 15) * 15;
  return DateTime(d.year, d.month, d.day, d.hour).add(Duration(minutes: minutes));
}

/// A start time more than a few minutes in the past is refused (as on the website).
bool _hasPassed(DateTime startsAt) => startsAt.isBefore(DateTime.now().subtract(const Duration(minutes: 5)));

String _optional(BuildContext context, String label) => '${context.tr(label)} (${context.tr('Optional')})';

String? _orNull(String text) => text.trim().isEmpty ? null : text.trim();

/// Returns true when a meeting was booked.
Future<bool?> showBookMeetingSheet(BuildContext context) => showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      useSafeArea: true,
      builder: (_) => const _BookMeetingSheet(),
    );

/// Returns the class and whether it should open right away ("Now"), or null when nothing was booked.
Future<({LiveSessionDto session, bool startNow})?> showBookClassSheet(BuildContext context) =>
    showModalBottomSheet<({LiveSessionDto session, bool startNow})>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      useSafeArea: true,
      builder: (_) => const _BookClassSheet(),
    );

/// Returns true when the meeting or class was cancelled.
Future<bool?> showCancelLiveSheet(BuildContext context, LiveSessionDto session) => showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      useSafeArea: true,
      builder: (_) => _CancelSheet(session: session),
    );

/* ---- Shared pieces --------------------------------------------------------------------------- */

class _SheetFrame extends StatelessWidget {
  const _SheetFrame({required this.title, this.subtitle, required this.children});

  final String title;
  final String? subtitle;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(20, 0, 20, 20),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(title, style: theme.textTheme.titleLarge),
            if (subtitle != null) ...[
              const SizedBox(height: 4),
              Text(subtitle!, style: theme.textTheme.bodySmall),
            ],
            const SizedBox(height: 16),
            ...children,
          ],
        ),
      ),
    );
  }
}

class _FieldLabel extends StatelessWidget {
  const _FieldLabel(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(bottom: 6),
        child: Text(text, style: Theme.of(context).textTheme.labelLarge),
      );
}

class _ErrorText extends StatelessWidget {
  const _ErrorText(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(top: 4, bottom: 8),
        child: Text(text, style: const TextStyle(color: ClassDeskColors.rose, fontSize: 13, fontWeight: FontWeight.w600)),
      );
}

/// Date and time of day, each with its own picker.
class _DateTimeFields extends StatelessWidget {
  const _DateTimeFields({required this.value, required this.onChanged});

  final DateTime value;
  final ValueChanged<DateTime> onChanged;

  Future<void> _pickDate(BuildContext context) async {
    final today = DateUtils.dateOnly(DateTime.now());
    final picked = await showDatePicker(
      context: context,
      initialDate: value.isBefore(today) ? today : value,
      firstDate: today,
      lastDate: today.add(const Duration(days: _maxDaysAhead)),
    );
    if (picked != null) onChanged(DateTime(picked.year, picked.month, picked.day, value.hour, value.minute));
  }

  Future<void> _pickTime(BuildContext context) async {
    final picked = await showTimePicker(context: context, initialTime: TimeOfDay.fromDateTime(value));
    if (picked != null) onChanged(DateTime(value.year, value.month, value.day, picked.hour, picked.minute));
  }

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(
          child: OutlinedButton.icon(
            onPressed: () => _pickDate(context),
            icon: const Icon(Icons.event_rounded, size: 18),
            label: Text(DateFormat('EEE, d MMM').format(value)),
          ),
        ),
        const SizedBox(width: 10),
        Expanded(
          child: OutlinedButton.icon(
            onPressed: () => _pickTime(context),
            icon: const Icon(Icons.schedule_rounded, size: 18),
            label: Text(DateFormat('h:mm a').format(value)),
          ),
        ),
      ],
    );
  }
}

class _LengthChips extends StatelessWidget {
  const _LengthChips({required this.lengths, required this.value, required this.onChanged});

  final List<int> lengths;
  final int value;
  final ValueChanged<int> onChanged;

  @override
  Widget build(BuildContext context) => Wrap(
        spacing: 8,
        runSpacing: 8,
        children: [
          for (final m in lengths)
            ChoiceChip(
              label: Text(liveMinutes(context, m)),
              selected: m == value,
              onSelected: (_) => onChanged(m),
            ),
        ],
      );
}

class _SheetButtons extends StatelessWidget {
  const _SheetButtons({
    required this.cancelLabel,
    required this.submitLabel,
    required this.submitIcon,
    required this.busy,
    required this.onSubmit,
    this.danger = false,
  });

  final String cancelLabel;
  final String submitLabel;
  final IconData submitIcon;
  final bool busy;
  final VoidCallback onSubmit;
  final bool danger;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(top: 8),
      child: Row(
        children: [
          Expanded(
            child: OutlinedButton(
              onPressed: busy ? null : () => Navigator.of(context).pop(),
              child: Text(cancelLabel),
            ),
          ),
          const SizedBox(width: 10),
          Expanded(
            child: FilledButton.icon(
              style: danger ? FilledButton.styleFrom(backgroundColor: ClassDeskColors.rose, foregroundColor: Colors.white) : null,
              onPressed: busy ? null : onSubmit,
              icon: busy
                  ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
                  : Icon(submitIcon, size: 18),
              label: Text(submitLabel, maxLines: 1, overflow: TextOverflow.ellipsis),
            ),
          ),
        ],
      ),
    );
  }
}

/* ---- Parent meeting ------------------------------------------------------------------------- */

class _BookMeetingSheet extends ConsumerStatefulWidget {
  const _BookMeetingSheet();

  @override
  ConsumerState<_BookMeetingSheet> createState() => _BookMeetingSheetState();
}

class _BookMeetingSheetState extends ConsumerState<_BookMeetingSheet> {
  final _searchCtrl = TextEditingController();
  final _titleCtrl = TextEditingController();
  final _agendaCtrl = TextEditingController();
  Timer? _debounce;
  String _query = '';
  List<MeetingStudentDto> _lastStudents = const [];
  MeetingStudentDto? _student;
  DateTime _startsAt = liveNextSlot();
  int _minutes = 20;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _debounce?.cancel();
    _searchCtrl.dispose();
    _titleCtrl.dispose();
    _agendaCtrl.dispose();
    super.dispose();
  }

  void _onSearch(String text) {
    _debounce?.cancel();
    _debounce = Timer(const Duration(milliseconds: 250), () {
      if (mounted) setState(() => _query = text.trim());
    });
  }

  Future<void> _submit() async {
    final student = _student;
    if (student == null) {
      setState(() => _error = context.tr('Choose the student this meeting is about.'));
      return;
    }
    if (_hasPassed(_startsAt)) {
      setState(() => _error = context.tr('Choose a start time that hasn’t passed yet.'));
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref.read(liveApiProvider).bookMeeting(
            studentId: student.studentId,
            startsAt: _startsAt,
            durationMinutes: _minutes,
            title: _orNull(_titleCtrl.text),
            agenda: _orNull(_agendaCtrl.text),
          );
      if (!mounted) return;
      showLiveSnack(context, context.tr('Meeting booked. The parents have been told.'));
      Navigator.of(context).pop(true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = liveErrorText(context, ref, e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final studentsAsync = ref.watch(meetingStudentsProvider(_query));
    final students = studentsAsync.valueOrNull;
    if (students != null) _lastStudents = students;
    final shown = students ?? _lastStudents;
    final student = _student;

    Widget studentList;
    if (studentsAsync.hasError && students == null) {
      studentList = Center(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Text(liveErrorText(context, ref, studentsAsync.error!), textAlign: TextAlign.center, style: theme.textTheme.bodySmall),
        ),
      );
    } else if (students == null && shown.isEmpty) {
      studentList = Center(child: Text(context.tr('Loading...'), style: theme.textTheme.bodySmall));
    } else if (shown.isEmpty) {
      studentList = Center(child: Text(context.tr('No students found'), style: theme.textTheme.bodySmall));
    } else {
      studentList = ListView.separated(
        padding: EdgeInsets.zero,
        itemCount: shown.length,
        separatorBuilder: (_, __) => Divider(height: 1, color: theme.dividerColor),
        itemBuilder: (context, i) {
          final st = shown[i];
          final selected = student?.studentId == st.studentId;
          final noParent = st.parentCount == 0;
          return Opacity(
            opacity: noParent ? 0.5 : 1,
            child: ListTile(
              dense: true,
              selected: selected,
              selectedTileColor: theme.colorScheme.primary.withValues(alpha: 0.08),
              // Nobody to invite: shown, but can't be chosen.
              onTap: noParent
                  ? null
                  : () => setState(() {
                        _student = st;
                        _error = null;
                      }),
              leading: AvatarInitials(name: st.fullName, size: 34),
              title: Text(st.fullName, maxLines: 1, overflow: TextOverflow.ellipsis),
              subtitle: Text(
                [
                  '${st.classRoomName} ${st.sectionName}'.trim(),
                  st.admissionNumber,
                  if (noParent) context.tr('No parent account'),
                ].where((x) => x.isNotEmpty).join(' · '),
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
              ),
              trailing: selected ? StatusPill(label: context.tr('Selected'), color: theme.colorScheme.primary) : null,
            ),
          );
        },
      );
    }

    return _SheetFrame(
      title: context.tr('Book a meeting'),
      subtitle: context.tr('The parents get a message with the time.'),
      children: [
        _FieldLabel(context.tr('Student')),
        TextField(
          controller: _searchCtrl,
          onChanged: _onSearch,
          textInputAction: TextInputAction.search,
          decoration: InputDecoration(
            prefixIcon: const Icon(Icons.search_rounded),
            hintText: context.tr('Search by name or admission number'),
          ),
        ),
        const SizedBox(height: 8),
        Container(
          height: 220,
          decoration: BoxDecoration(
            border: Border.all(color: theme.dividerColor),
            borderRadius: BorderRadius.circular(14),
          ),
          clipBehavior: Clip.antiAlias,
          child: studentList,
        ),
        const SizedBox(height: 16),
        _FieldLabel(context.tr('Date and time')),
        _DateTimeFields(value: _startsAt, onChanged: (v) => setState(() => _startsAt = v)),
        const SizedBox(height: 16),
        _FieldLabel(context.tr('Duration')),
        _LengthChips(lengths: _meetingLengths, value: _minutes, onChanged: (m) => setState(() => _minutes = m)),
        const SizedBox(height: 16),
        TextField(
          controller: _titleCtrl,
          maxLength: 160,
          textCapitalization: TextCapitalization.sentences,
          decoration: InputDecoration(
            labelText: _optional(context, 'Title'),
            counterText: '',
            helperText: student == null
                ? null
                : context.tr('Leave empty to use “{title}”.', {
                    'title': context.tr('Meeting about {student}', {'student': student.fullName}),
                  }),
            helperMaxLines: 2,
          ),
        ),
        const SizedBox(height: 12),
        TextField(
          controller: _agendaCtrl,
          maxLength: 1000,
          minLines: 2,
          maxLines: 4,
          textCapitalization: TextCapitalization.sentences,
          decoration: InputDecoration(
            labelText: _optional(context, 'Notes for the parents'),
            hintText: context.tr('What you would like to talk about'),
            counterText: '',
            alignLabelWithHint: true,
          ),
        ),
        const SizedBox(height: 8),
        if (_error != null) _ErrorText(_error!),
        _SheetButtons(
          cancelLabel: context.tr('Cancel'),
          submitLabel: context.tr('Book meeting'),
          submitIcon: Icons.event_available_rounded,
          busy: _busy,
          onSubmit: _submit,
        ),
      ],
    );
  }
}

/* ---- Online class --------------------------------------------------------------------------- */

class _BookClassSheet extends ConsumerStatefulWidget {
  const _BookClassSheet();

  @override
  ConsumerState<_BookClassSheet> createState() => _BookClassSheetState();
}

class _BookClassSheetState extends ConsumerState<_BookClassSheet> {
  final _titleCtrl = TextEditingController();
  final _agendaCtrl = TextEditingController();
  String? _targetKey;
  bool _now = true;
  DateTime _startsAt = liveNextSlot();
  int _minutes = 45;
  bool _autoAttendance = true;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _titleCtrl.dispose();
    _agendaCtrl.dispose();
    super.dispose();
  }

  Future<void> _submit(LiveClassOptionsDto options, Terms t) async {
    final target = options.targets.where((x) => x.key == _targetKey).firstOrNull;
    if (target == null) {
      setState(() => _error = context.tr('Choose the {section} and subject.', {'section': t.section}));
      return;
    }
    if (!_now && _hasPassed(_startsAt)) {
      setState(() => _error = context.tr('Choose a start time that hasn’t passed yet.'));
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final session = await ref.read(liveApiProvider).bookClass(
            sectionId: target.sectionId,
            subjectId: target.subjectId,
            startsAt: _now ? null : _startsAt,
            durationMinutes: _minutes,
            title: _orNull(_titleCtrl.text),
            agenda: _orNull(_agendaCtrl.text),
            autoAttendance: options.attendanceOn && _autoAttendance,
          );
      if (!mounted) return;
      if (!_now) showLiveSnack(context, context.tr('Online class booked. Students get a message.'));
      Navigator.of(context).pop((session: session, startNow: _now));
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = liveErrorText(context, ref, e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = ref.watch(termsProvider);
    final optionsAsync = ref.watch(liveClassOptionsProvider);
    final options = optionsAsync.valueOrNull;

    if (options == null) {
      return _SheetFrame(
        title: context.tr('New online class'),
        subtitle: context.tr('Start now, or book it for later.'),
        children: [
          SizedBox(
            height: 160,
            child: Center(
              child: optionsAsync.hasError
                  ? Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        Text(liveErrorText(context, ref, optionsAsync.error!), textAlign: TextAlign.center),
                        const SizedBox(height: 10),
                        OutlinedButton.icon(
                          onPressed: () => ref.invalidate(liveClassOptionsProvider),
                          icon: const Icon(Icons.refresh_rounded, size: 18),
                          label: Text(context.tr('Try Again')),
                        ),
                      ],
                    )
                  : const CircularProgressIndicator(),
            ),
          ),
        ],
      );
    }

    final target = options.targets.where((x) => x.key == _targetKey).firstOrNull;
    return _SheetFrame(
      title: context.tr('New online class'),
      subtitle: context.tr('Start now, or book it for later.'),
      children: [
        DropdownButtonFormField<String>(
          initialValue: _targetKey,
          isExpanded: true,
          hint: Text(context.tr('Choose…')),
          decoration: InputDecoration(labelText: context.tr('{Section} and subject', {'Section': t.Section})),
          items: [
            for (final x in options.targets)
              DropdownMenuItem(
                value: x.key,
                child: Text(
                  '${x.classRoomName} ${x.sectionName} · ${x.subjectName} (${x.studentCount == 1 ? context.tr('1 student') : context.tr('{n} students', {'n': x.studentCount})})',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                ),
              ),
          ],
          onChanged: (v) => setState(() {
            _targetKey = v;
            _error = null;
          }),
        ),
        const SizedBox(height: 16),
        _FieldLabel(context.tr('When')),
        SegmentedButton<bool>(
          segments: [
            ButtonSegment(value: true, label: Text(context.tr('Now')), icon: const Icon(Icons.podcasts_rounded)),
            ButtonSegment(value: false, label: Text(context.tr('Later')), icon: const Icon(Icons.event_rounded)),
          ],
          selected: {_now},
          onSelectionChanged: (sel) => setState(() {
            _now = sel.first;
            _error = null;
          }),
        ),
        if (!_now) ...[
          const SizedBox(height: 10),
          _DateTimeFields(value: _startsAt, onChanged: (v) => setState(() => _startsAt = v)),
        ],
        const SizedBox(height: 16),
        _FieldLabel(context.tr('Duration')),
        _LengthChips(lengths: _classLengths, value: _minutes, onChanged: (m) => setState(() => _minutes = m)),
        const SizedBox(height: 16),
        TextField(
          controller: _titleCtrl,
          maxLength: 160,
          textCapitalization: TextCapitalization.sentences,
          decoration: InputDecoration(
            labelText: _optional(context, 'Title'),
            counterText: '',
            helperText: target == null
                ? null
                : context.tr('Leave empty to use “{title}”.', {
                    'title': context.tr('{subject} online class', {'subject': target.subjectName}),
                  }),
            helperMaxLines: 2,
          ),
        ),
        const SizedBox(height: 12),
        TextField(
          controller: _agendaCtrl,
          maxLength: 1000,
          minLines: 2,
          maxLines: 4,
          textCapitalization: TextCapitalization.sentences,
          decoration: InputDecoration(
            labelText: _optional(context, 'Notes for students'),
            hintText: context.tr('Topic, or what to keep ready'),
            counterText: '',
            alignLabelWithHint: true,
          ),
        ),
        if (options.attendanceOn)
          SwitchListTile(
            contentPadding: EdgeInsets.zero,
            value: _autoAttendance,
            onChanged: (v) => setState(() => _autoAttendance = v),
            title: Text(context.tr('Mark attendance automatically')),
            subtitle: Text(context.tr(
              'When the class ends, students who joined are marked present and the rest absent. You can still change it in Attendance.',
            )),
          ),
        const SizedBox(height: 8),
        if (_error != null) _ErrorText(_error!),
        _SheetButtons(
          cancelLabel: context.tr('Cancel'),
          submitLabel: _now ? context.tr('Start class') : context.tr('Book class'),
          submitIcon: _now ? Icons.podcasts_rounded : Icons.event_available_rounded,
          busy: _busy,
          onSubmit: () => _submit(options, t),
        ),
      ],
    );
  }
}

/* ---- Cancel --------------------------------------------------------------------------------- */

class _CancelSheet extends ConsumerStatefulWidget {
  const _CancelSheet({required this.session});

  final LiveSessionDto session;

  @override
  ConsumerState<_CancelSheet> createState() => _CancelSheetState();
}

class _CancelSheetState extends ConsumerState<_CancelSheet> {
  final _reasonCtrl = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _reasonCtrl.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final s = widget.session;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref.read(liveApiProvider).cancel(s.kind, s.id, reason: _orNull(_reasonCtrl.text));
      if (!mounted) return;
      showLiveSnack(context, context.tr('Cancelled. Everyone invited has been told.'));
      Navigator.of(context).pop(true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = liveErrorText(context, ref, e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = widget.session;
    return _SheetFrame(
      title: s.isMeeting ? context.tr('Cancel this meeting?') : context.tr('Cancel this class?'),
      subtitle: '${liveSessionTitle(context, s)} · ${liveWhen(context, s.scheduledStartUtc, s.scheduledEndUtc)}',
      children: [
        TextField(
          controller: _reasonCtrl,
          maxLength: 300,
          textCapitalization: TextCapitalization.sentences,
          decoration: InputDecoration(
            labelText: _optional(context, 'Reason'),
            helperText: context.tr('Everyone invited gets a message with this reason.'),
            helperMaxLines: 2,
          ),
        ),
        const SizedBox(height: 8),
        if (_error != null) _ErrorText(_error!),
        _SheetButtons(
          cancelLabel: context.tr('Keep it'),
          submitLabel: context.tr('Cancel::booking'),
          submitIcon: Icons.cancel_outlined,
          busy: _busy,
          danger: true,
          onSubmit: _submit,
        ),
      ],
    );
  }
}
