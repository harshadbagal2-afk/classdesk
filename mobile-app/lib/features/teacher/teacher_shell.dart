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
import 'teacher_attendance_tab.dart';
import 'teacher_exams_tab.dart';
import 'teacher_homework_tab.dart';
import 'teacher_tools_screens.dart';

class TeacherShell extends ConsumerStatefulWidget {
  const TeacherShell({super.key});

  @override
  ConsumerState<TeacherShell> createState() => _TeacherShellState();
}

class _TeacherShellState extends ConsumerState<TeacherShell> {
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
        page: _TeacherHomeTab(
          homeAsync: homeAsync,
          onNavigateTab: (tab) => setState(() => _tab = tab),
        ),
      ),
      if (modules.has(InstituteModule.attendance))
        ShellTab(
          id: 'attendance',
          label: s.tabAttendance,
          icon: const Icon(Icons.fact_check_outlined),
          selectedIcon: const Icon(Icons.fact_check_rounded),
          page: const TeacherAttendanceTab(),
        ),
      if (modules.has(InstituteModule.homework))
        ShellTab(
          id: 'homework',
          label: s.tabHomework,
          icon: const Icon(Icons.assignment_outlined),
          selectedIcon: const Icon(Icons.assignment_rounded),
          page: const TeacherHomeworkTab(),
        ),
      if (modules.has(InstituteModule.exams))
        ShellTab(
          id: 'exams',
          label: s.tabExams,
          icon: const Icon(Icons.quiz_outlined),
          selectedIcon: const Icon(Icons.quiz_rounded),
          page: const TeacherExamsTab(),
        ),
      ShellTab(
        id: 'more',
        label: s.tabMore,
        icon: const Icon(Icons.grid_view_outlined),
        selectedIcon: const Icon(Icons.grid_view_rounded),
        page: MoreAccountTab(
          roleCode: 'TEACHER',
          modules: [
            if (modules.has(InstituteModule.onlineClasses))
              MoreModule(
                icon: Icons.videocam_outlined,
                title: context.tr('Online classes'),
                subtitle: context.tr('Teach live from ClassDesk'),
                open: (_) => const LiveSessionsScreen(kind: LiveKind.onlineClass, canBook: true),
              ),
            if (modules.has(InstituteModule.parentMeetings))
              MoreModule(
                icon: Icons.handshake_outlined,
                title: context.tr('Parent–teacher meetings'),
                subtitle: context.tr('Video meetings with parents'),
                open: (_) => const LiveSessionsScreen(kind: LiveKind.parentMeeting, canBook: true),
              ),
            if (modules.has(InstituteModule.timetable))
              MoreModule(
                icon: Icons.calendar_view_week_rounded,
                title: context.tr('My Schedule & Substitutions'),
                subtitle: context.tr('Weekly classes and substitute periods assigned'),
                open: (_) => const TeacherScheduleScreen(),
              ),
            if (modules.has(InstituteModule.marks))
              MoreModule(
                icon: Icons.edit_note_rounded,
                title: context.tr('Marks Entry Keypad'),
                subtitle: context.tr('Quick entry for assigned {sections} & subjects only', {'sections': t.sections}),
                open: (_) => const TeacherMarksEntryScreen(),
              ),
            if (modules.has(InstituteModule.leaves))
              MoreModule(
                icon: Icons.event_available_outlined,
                title: context.tr('Leave Requests'),
                subtitle: context.tr('Approve or reject leaves for your classes'),
                open: (_) => const TeacherLeavesReviewScreen(),
              ),
            if (noticesOn)
              MoreModule(
                icon: Icons.campaign_outlined,
                title: context.tr('Post Class Notice'),
                subtitle: context.tr('Scoped strictly to your assigned {sections}', {'sections': t.sections}),
                open: (_) => const TeacherPostNoticeScreen(),
              ),
            if (modules.has(InstituteModule.materials))
              MoreModule(
                icon: Icons.menu_book_outlined,
                title: context.tr('Study Material Upload'),
                subtitle: context.tr('Share PDFs, notes & video links with classes'),
                open: (_) => const TeacherUploadMaterialScreen(),
              ),
          ],
        ),
      ),
    ];
    final index = shellTabIndex(tabs, _tab);

    final title = tabs[index].id == 'home' ? context.tr('Teaching Day') : tabs[index].label;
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
                  ? Badge(label: Text('${d.unreadNoticesCount}'), child: const Icon(Icons.notifications_outlined))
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

class _TeacherHomeTab extends ConsumerWidget {
  const _TeacherHomeTab({required this.homeAsync, required this.onNavigateTab});

  final AsyncValue<MobileHomeResponse> homeAsync;

  /// Opens another tab by its id ('attendance', 'homework', …).
  final ValueChanged<String> onNavigateTab;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final terms = ref.watch(termsProvider);
    final modules = ref.watch(moduleAccessProvider);
    return homeAsync.when(
      loading: () => const HomeSkeleton(kpiRows: 2),
      error: (err, _) => ErrorStateView(
        message: err.toString(),
        onRetry: () => ref.invalidate(mobileHomeProvider),
      ),
      data: (data) {
        final t = data.teacher;
        if (t == null) {
          return EmptyStateView(
            icon: Icons.co_present_outlined,
            title: context.tr('No active {teacher} profile', {'teacher': terms.teacher}),
            message: context.tr(
              'Ask your {institute} admin to assign {sections} and subjects to your account.',
              {'institute': terms.institute, 'sections': terms.sections},
            ),
          );
        }

        final kpis = <Widget>[
          if (modules.has(InstituteModule.attendance))
            KpiMetricCard(
              onTap: () => onNavigateTab('attendance'),
              label: context.tr('Unmarked Today'),
              value: '${t.unmarkedTodayCount}',
              icon: Icons.fact_check_outlined,
              accentColor: t.unmarkedTodayCount > 0 ? ClassDeskColors.rose : ClassDeskColors.emerald,
            ),
          if (modules.has(InstituteModule.leaves))
            KpiMetricCard(
              onTap: () => Navigator.of(context).push(
                MaterialPageRoute<void>(builder: (_) => const TeacherLeavesReviewScreen()),
              ),
              label: context.tr('Pending Leaves'),
              value: '${t.pendingLeavesCount}',
              icon: Icons.event_note_outlined,
              accentColor: t.pendingLeavesCount > 0 ? ClassDeskColors.amber : ClassDeskColors.indigoLight,
            ),
          if (modules.has(InstituteModule.homework))
            KpiMetricCard(
              onTap: () => onNavigateTab('homework'),
              label: context.tr('HW to Grade'),
              value: '${t.pendingHomeworkGradingCount}',
              icon: Icons.assignment_turned_in_outlined,
              accentColor: ClassDeskColors.violet,
            ),
          if (modules.has(InstituteModule.exams))
            KpiMetricCard(
              onTap: () => onNavigateTab('exams'),
              label: context.tr('Exams to Check'),
              value: '${t.pendingExamGradingCount}',
              icon: Icons.rate_review_outlined,
              accentColor: ClassDeskColors.cyan,
            ),
        ];
        final actions = <Widget>[
          if (modules.has(InstituteModule.marks))
            QuickActionChip(
              icon: Icons.edit_note_rounded,
              label: context.tr('Marks Entry'),
              onPressed: () => Navigator.of(context).push(
                MaterialPageRoute<void>(builder: (_) => const TeacherMarksEntryScreen()),
              ),
            ),
          if (modules.has(InstituteModule.notices))
            QuickActionChip(
              icon: Icons.campaign_outlined,
              label: context.tr('Class Notice'),
              onPressed: () => Navigator.of(context).push(
                MaterialPageRoute<void>(builder: (_) => const TeacherPostNoticeScreen()),
              ),
            ),
          if (modules.has(InstituteModule.materials))
            QuickActionChip(
              icon: Icons.upload_file_rounded,
              label: context.tr('Upload Material'),
              onPressed: () => Navigator.of(context).push(
                MaterialPageRoute<void>(builder: (_) => const TeacherUploadMaterialScreen()),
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
                badgeLabel: context.tr(
                  '{count} assigned',
                  {'count': terms.count(t.assignedSectionCount, TermKey.section)},
                ),
                title: context.tr('Good day, {name}', {'name': t.fullName.split(' ').first}),
                subtitle: context.tr('Scoped strictly to your classes & subjects'),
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
                SectionHeader(title: context.tr("Today's Teaching Schedule")),
                const SizedBox(height: 10),
                TimetableStripCard(
                  slots: t.todayClasses,
                  showClassSection: true,
                  highlightNow: true,
                  emptyText: context.tr('No classes or substitute periods scheduled for you today.'),
                ),
              ],
            ]),
            ),
          ),
        );
      },
    );
  }
}
