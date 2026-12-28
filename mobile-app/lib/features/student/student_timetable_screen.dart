import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../app/i18n.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import 'student_providers.dart';

class StudentTimetableTab extends ConsumerStatefulWidget {
  const StudentTimetableTab({super.key});

  @override
  ConsumerState<StudentTimetableTab> createState() => _StudentTimetableTabState();
}

class _StudentTimetableTabState extends ConsumerState<StudentTimetableTab> {
  static const _weekDays = [
    'Monday',
    'Tuesday',
    'Wednesday',
    'Thursday',
    'Friday',
    'Saturday',
  ];

  bool _showTodayOnly = true;
  late String _selectedDay;

  @override
  void initState() {
    super.initState();
    final idx = DateTime.now().weekday - 1;
    _selectedDay = (idx >= 0 && idx < _weekDays.length) ? _weekDays[idx] : 'Monday';
  }

  @override
  Widget build(BuildContext context) {
    final todayAsync = ref.watch(studentTodayTimetableProvider);
    final weeklyAsync = ref.watch(studentWeeklyTimetableProvider);

    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
          child: SegmentedButton<bool>(
            segments: [
              ButtonSegment(value: true, label: Text(context.tr('Today')), icon: const Icon(Icons.today_rounded)),
              ButtonSegment(value: false, label: Text(context.tr('Weekly')), icon: const Icon(Icons.view_week_rounded)),
            ],
            selected: {_showTodayOnly},
            onSelectionChanged: (sel) {
              Motion.selectionHaptic();
              setState(() => _showTodayOnly = sel.first);
            },
          ),
        ),
        if (!_showTodayOnly)
          SizedBox(
            height: 46,
            child: ListView.separated(
              padding: const EdgeInsets.symmetric(horizontal: 16),
              scrollDirection: Axis.horizontal,
              itemCount: _weekDays.length,
              separatorBuilder: (_, __) => const SizedBox(width: 8),
              itemBuilder: (_, idx) {
                final day = _weekDays[idx];
                return ChoiceChip(
                  // Short day names ('Mon'…'Sat') are keys in strings_student.dart.
                  label: Text(context.tr(day.substring(0, 3))),
                  selected: _selectedDay == day,
                  onSelected: (_) {
                    if (_selectedDay != day) Motion.selectionHaptic();
                    setState(() => _selectedDay = day);
                  },
                );
              },
            ),
          ),
        const SizedBox(height: 8),
        Expanded(
          child: _showTodayOnly
              ? todayAsync.when(
                  loading: () => const ListSkeleton(itemCount: 4),
                  error: (e, _) => ErrorStateView(
                    message: e.toString(),
                    onRetry: () => ref.invalidate(studentTodayTimetableProvider),
                  ),
                  data: (slots) => RefreshIndicator(
                    onRefresh: () async => ref.refresh(studentTodayTimetableProvider.future),
                    child: ListView(
                      padding: const EdgeInsets.all(16),
                      children: [
                        TimetableStripCard(
                          slots: slots,
                          highlightNow: true,
                          emptyText: context.tr('No classes scheduled today. Enjoy your study time!'),
                        ),
                      ],
                    ),
                  ),
                )
              : weeklyAsync.when(
                  loading: () => const ListSkeleton(itemCount: 4),
                  error: (e, _) => ErrorStateView(
                    message: e.toString(),
                    onRetry: () => ref.invalidate(studentWeeklyTimetableProvider),
                  ),
                  data: (slots) {
                    final filtered = slots
                        .where((s) => s.dayOfWeek.toLowerCase() == _selectedDay.toLowerCase())
                        .toList()
                      ..sort((a, b) => a.periodNumber.compareTo(b.periodNumber));
                    return RefreshIndicator(
                      onRefresh: () async => ref.refresh(studentWeeklyTimetableProvider.future),
                      // Keyed by day so each day's periods cascade in when picked.
                      child: ListView(
                        key: ValueKey(_selectedDay),
                        padding: const EdgeInsets.all(16),
                        children: [
                          SectionHeader(
                            title: context.tr(_selectedDay),
                            // Names the date, since substitutes / cancelled periods shown are for it.
                            subtitle: timetableDaySubtitle(context, _selectedDay, filtered.length),
                          ),
                          const SizedBox(height: 10),
                          TimetableStripCard(
                            slots: filtered,
                            highlightNow: _weekDays.indexOf(_selectedDay) == DateTime.now().weekday - 1,
                            emptyText: context.tr('No periods scheduled on {day}.', {'day': context.tr(_selectedDay)}),
                          ),
                        ],
                      ),
                    );
                  },
                ),
        ),
      ],
    );
  }
}
