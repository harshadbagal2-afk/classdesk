import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../app/i18n.dart';
import '../../app/terms.dart';
import '../../app/theme.dart';
import '../../core/models/institute_modules.dart';
import '../../core/models/live_models.dart';
import '../../core/models/mobile_models.dart';
import '../../shared/widgets/classdesk_widgets.dart';
import '../../shared/widgets/motion.dart';
import '../auth/auth_controller.dart';
import '../home/mobile_home_provider.dart';
import '../live/live_sessions_screen.dart';
import '../notifications/notification_center_screen.dart';
import 'student_attendance_screen.dart';
import 'student_homework_screen.dart';
import 'student_leaves_screen.dart';
import 'student_materials_notices_screens.dart';
import 'student_results_fees_screens.dart';
import 'student_timetable_screen.dart';

class StudentShell extends ConsumerStatefulWidget {
  const StudentShell({super.key});

  @override
  ConsumerState<StudentShell> createState() => _StudentShellState();
}

class _StudentShellState extends ConsumerState<StudentShell> {
  String _tab = 'home';

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final t = ref.watch(termsProvider);
    final modules = ref.watch(moduleAccessProvider);
    final homeAsync = ref.watch(mobileHomeProvider);
    final noticesOn = modules.has(InstituteModule.notices);

    // Features switched off for the institute have no tab, card or shortcut.
    final tabs = [
      ShellTab(
        id: 'home',
        label: s.tabHome,
        icon: const Icon(Icons.home_outlined),
        selectedIcon: const Icon(Icons.home_rounded),
        page: _StudentHomeTab(
          homeAsync: homeAsync,
          onNavigateTab: (tab) => setState(() => _tab = tab),
        ),
      ),
      if (modules.has(InstituteModule.timetable))
        ShellTab(
          id: 'timetable',
          label: s.tabTimetable,
          icon: const Icon(Icons.calendar_today_outlined),
          selectedIcon: const Icon(Icons.calendar_today_rounded),
          page: const StudentTimetableTab(),
        ),
      if (modules.has(InstituteModule.attendance))
        ShellTab(
          id: 'attendance',
          label: s.tabAttendance,
          icon: const Icon(Icons.fact_check_outlined),
          selectedIcon: const Icon(Icons.fact_check_rounded),
          page: const StudentAttendanceTab(),
        ),
      if (modules.has(InstituteModule.exams))
        ShellTab(
          id: 'exams',
          label: s.tabExams,
          icon: const Icon(Icons.quiz_outlined),
          selectedIcon: const Icon(Icons.quiz_rounded),
          page: const StudentExamsTab(),
        ),
      ShellTab(
        id: 'more',
        label: s.tabMore,
        icon: const Icon(Icons.grid_view_outlined),
        selectedIcon: const Icon(Icons.grid_view_rounded),
        page: MoreAccountTab(
          roleCode: 'STUDENT',
          modules: [
            if (modules.has(InstituteModule.onlineClasses))
              MoreModule(
                icon: Icons.videocam_outlined,
                title: context.tr('Online classes'),
                subtitle: context.tr('Live classes with your {teachers}', {'teachers': t.teachers}),
                open: (_) => const LiveSessionsScreen(kind: LiveKind.onlineClass),
              ),
            if (modules.has(InstituteModule.homework))
              MoreModule(
                icon: Icons.assignment_outlined,
                title: context.tr('Homework & Submissions'),
                subtitle: context.tr('Upload files or text answers and check feedback'),
                open: (_) => const StudentHomeworkScreen(),
              ),
            if (modules.has(InstituteModule.marks))
              MoreModule(
                icon: Icons.insights_rounded,
                title: context.tr('Results & {ReportCard}', {'ReportCard': t.ReportCard}),
                subtitle: context.tr('Subject marks, grades, rank & PDF {reportCard}', {'reportCard': t.reportCard}),
                open: (_) => const StudentResultsScreen(),
              ),
            if (modules.has(InstituteModule.fees))
              MoreModule(
                icon: Icons.account_balance_wallet_outlined,
                title: context.tr('Fees & Payments'),
                subtitle: context.tr('Pending dues, secure online payment & receipts'),
                open: (_) => const StudentFeesScreen(),
              ),
            // The academic calendar always stays; notices only while they're switched on.
            if (noticesOn)
              MoreModule(
                icon: Icons.campaign_outlined,
                title: context.tr('Notices & Academic Calendar'),
                subtitle: context.tr('{Institute} & {cls} announcements and holidays', {'Institute': t.Institute, 'cls': t.cls}),
                open: (_) => const StudentNoticesScreen(),
              )
            else
              MoreModule(
                icon: Icons.event_outlined,
                title: context.tr('Academic Calendar'),
                subtitle: context.tr('Holidays, exams and {institute} events', {'institute': t.institute}),
                open: (_) => const StudentNoticesScreen(showCalendar: true),
              ),
            if (modules.has(InstituteModule.materials))
              MoreModule(
                icon: Icons.menu_book_outlined,
                title: context.tr('Study Material'),
                subtitle: context.tr('Recorded videos, PDFs & notes'),
                open: (_) => const StudentMaterialsScreen(),
              ),
            if (modules.has(InstituteModule.leaves))
              MoreModule(
                icon: Icons.event_note_outlined,
                title: context.tr('Leave Requests'),
                subtitle: context.tr('Apply for leave and track approval status'),
                open: (_) => const StudentLeavesScreen(),
              ),
          ],
        ),
      ),
    ];
    final index = shellTabIndex(tabs, _tab);

    final title = tabs[index].id == 'home' ? context.tr('Student Hub') : tabs[index].label;
    return Scaffold(
      appBar: AppBar(
        title: SoftSwitcher(child: Text(title, key: ValueKey(title))),
        actions: [
          IconButton(
            tooltip: s.notifications,
            onPressed: () => Navigator.of(context).push(
              MaterialPageRoute<void>(builder: (_) => const NotificationCenterScreen()),
            ),
            icon: homeAsync.maybeWhen(
              data: (d) => noticesOn && d.unreadNoticesCount > 0
                  ? Badge(
                      label: Text('${d.unreadNoticesCount}'),
                      child: const Icon(Icons.notifications_outlined),
                    )
                  : const Icon(Icons.notifications_outlined),
              orElse: () => const Icon(Icons.notifications_outlined),
            ),
          ),
        ],
      ),
      body: FadeIndexedStack(index: index, children: shellTabPages(tabs)),
      bottomNavigationBar: ClassDeskNavBar(
        selectedIndex: index,
        onDestinationSelected: (i) => setState(() => _tab = tabs[i].id),
        destinations: shellTabDestinations(tabs),
      ),
    );
  }
}

class _StudentHomeTab extends ConsumerWidget {
  const _StudentHomeTab({required this.homeAsync, required this.onNavigateTab});

  final AsyncValue<MobileHomeResponse> homeAsync;

  /// Opens another tab by its id ('attendance', 'exams', …).
  final ValueChanged<String> onNavigateTab;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final t = ref.watch(termsProvider);
    final modules = ref.watch(moduleAccessProvider);
    return homeAsync.when(
      loading: () => const HomeSkeleton(),
      error: (err, _) => ErrorStateView(
        message: err.toString(),
        onRetry: () => ref.invalidate(mobileHomeProvider),
      ),
      data: (data) {
        final st = data.student;
        if (st == null) {
          return EmptyStateView(
            icon: Icons.school_outlined,
            title: context.tr('No student profile found'),
            message: context.tr(
              'Ask your {institute} admin to link your account to an active {academicYear} enrollment.',
              {'institute': t.institute, 'academicYear': t.academicYear},
            ),
          );
        }
        final attendanceOn = modules.has(InstituteModule.attendance);
        final kpis = <Widget>[
          if (modules.has(InstituteModule.homework))
            KpiMetricCard(
              onTap: () => Navigator.of(context).push(
                MaterialPageRoute<void>(builder: (_) => const StudentHomeworkScreen()),
              ),
              label: context.tr('Pending Homework'),
              value: '${st.pendingHomeworkCount}',
              icon: Icons.assignment_outlined,
              accentColor: st.pendingHomeworkCount > 0 ? ClassDeskColors.amber : ClassDeskColors.emerald,
            ),
          if (modules.has(InstituteModule.fees))
            KpiMetricCard(
              onTap: () => Navigator.of(context).push(
                MaterialPageRoute<void>(builder: (_) => const StudentFeesScreen()),
              ),
              label: context.tr('Pending Fees'),
              value: MoneyFormat.formatPaise(st.pendingFeesMinor),
              icon: Icons.account_balance_wallet_outlined,
              accentColor: st.overdueFeesMinor > 0 ? ClassDeskColors.rose : ClassDeskColors.indigoLight,
              caption: st.overdueFeesMinor > 0
                  ? context.tr('{amount} overdue', {'amount': MoneyFormat.formatPaise(st.overdueFeesMinor)})
                  : st.nextFeeDueDate != null
                      ? context.tr('Due {date}', {'date': st.nextFeeDueDate})
                      : context.tr('All clear'),
            ),
        ];
        final actions = <Widget>[
          if (attendanceOn)
            QuickActionChip(
              icon: Icons.qr_code_scanner_rounded,
              label: context.tr('QR Attendance'),
              onPressed: () => onNavigateTab('attendance'),
            ),
          if (modules.has(InstituteModule.marks))
            QuickActionChip(
              icon: Icons.insights_rounded,
              label: context.tr('Results PDF'),
              onPressed: () => Navigator.of(context).push(
                MaterialPageRoute<void>(builder: (_) => const StudentResultsScreen()),
              ),
            ),
          if (modules.has(InstituteModule.materials))
            QuickActionChip(
              icon: Icons.menu_book_outlined,
              label: context.tr('Materials'),
              onPressed: () => Navigator.of(context).push(
                MaterialPageRoute<void>(builder: (_) => const StudentMaterialsScreen()),
              ),
            ),
          if (modules.has(InstituteModule.leaves))
            QuickActionChip(
              icon: Icons.event_note_outlined,
              label: context.tr('Apply Leave'),
              onPressed: () => Navigator.of(context).push(
                MaterialPageRoute<void>(builder: (_) => const StudentLeavesScreen()),
              ),
            ),
        ];

        return RefreshIndicator(
          onRefresh: () => refreshHome(ref),
          child: EntranceScope(
            child: ListView(
            padding: const EdgeInsets.all(16),
            children: staggered([
              GradientHeroCard(
                badgeLabel:
                    '${st.classRoomName} · ${t.sectionLabel(st.sectionName)} · ${context.tr('Roll {roll}', {'roll': st.rollNumber})}',
                title: context.tr('Hi, {name}', {'name': st.fullName.split(' ').first}),
                subtitle: data.academicYearName != null
                    ? '${t.AcademicYear} ${data.academicYearName}'
                    : context.tr('Your daily learning dashboard'),
                trailing: attendanceOn ? AttendanceRing(percent: st.attendancePercent, isLow: st.isLowAttendance) : null,
                bottom: attendanceOn && st.isLowAttendance
                    ? Container(
                        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
                        decoration: BoxDecoration(
                          color: ClassDeskColors.rose.withValues(alpha: 0.24),
                          borderRadius: BorderRadius.circular(12),
                        ),
                        child: Row(
                          children: [
                            const Icon(Icons.warning_amber_rounded, color: Colors.white, size: 18),
                            const SizedBox(width: 8),
                            Expanded(
                              child: Text(
                                context.tr('Attendance is below the required 75%. Attend classes regularly.'),
                                style: const TextStyle(color: Colors.white, fontSize: 12, fontWeight: FontWeight.w600),
                              ),
                            ),
                          ],
                        ),
                      )
                    : null,
              ),
              if (kpis.isNotEmpty) ...[
                const SizedBox(height: 16),
                ...kpiRows(kpis),
              ],
              if (actions.isNotEmpty) ...[
                const SizedBox(height: 14),
                Wrap(spacing: 8, runSpacing: 8, children: actions),
              ],
              if (modules.has(InstituteModule.timetable)) ...[
                const SizedBox(height: 20),
                SectionHeader(title: context.tr("Today's Classes")),
                const SizedBox(height: 10),
                TimetableStripCard(
                  slots: st.todayClasses,
                  highlightNow: true,
                  emptyText: context.tr('No classes scheduled today. Catch up on homework or study material!'),
                ),
              ],
              if (modules.has(InstituteModule.exams)) ...[
                const SizedBox(height: 18),
                SectionHeader(title: context.tr('Upcoming / Live Exams')),
                const SizedBox(height: 10),
                if (st.nextExams.isEmpty)
                  SurfaceCard(
                    child: Padding(
                      padding: const EdgeInsets.all(16),
                      child: Text(context.tr('No upcoming online exams published right now.')),
                    ),
                  )
                else
                  ...st.nextExams.map((ex) {
                    final live = ex.isRunning(data.serverNowUtc);
                    return Padding(
                      padding: const EdgeInsets.only(bottom: 10),
                      child: SurfaceCard(
                        onTap: () => onNavigateTab('exams'),
                        child: ListTile(
                          leading: Container(
                            width: 40,
                            height: 40,
                            decoration: BoxDecoration(
                              color: (live ? ClassDeskColors.emerald : ClassDeskColors.indigoLight).withValues(alpha: 0.1),
                              borderRadius: BorderRadius.circular(12),
                            ),
                            child: Icon(
                              live ? Icons.play_arrow_rounded : Icons.schedule_rounded,
                              color: live ? ClassDeskColors.emerald : ClassDeskColors.indigoLight,
                              size: 22,
                            ),
                          ),
                          title: Text(ex.title, style: Theme.of(context).textTheme.titleMedium),
                          subtitle: Text(context.tr('{subject} · {minutes} min · {marks} marks', {
                            'subject': ex.subjectName,
                            'minutes': ex.durationMinutes,
                            'marks': ex.totalMarks.round(),
                          })),
                          trailing: StatusPill(
                            label: live ? context.tr('LIVE') : context.tr(ex.myAttemptStatus ?? 'Upcoming'),
                            color: live ? ClassDeskColors.emerald : ClassDeskColors.violet,
                            pulse: live,
                          ),
                        ),
                      ),
                    );
                  }),
              ],
            ]),
            ),
          ),
        );
      },
    );
  }
}
