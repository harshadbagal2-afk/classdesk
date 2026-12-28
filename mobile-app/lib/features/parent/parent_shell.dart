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
import '../student/student_leaves_screen.dart';
import '../student/student_materials_notices_screens.dart';
import 'parent_tabs.dart';

class ParentShell extends ConsumerStatefulWidget {
  const ParentShell({super.key});

  @override
  ConsumerState<ParentShell> createState() => _ParentShellState();
}

class _ParentShellState extends ConsumerState<ParentShell> {
  String _tab = 'home';

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final t = ref.watch(termsProvider);
    final modules = ref.watch(moduleAccessProvider);
    final homeAsync = ref.watch(mobileHomeProvider);
    final noticesOn = modules.has(InstituteModule.notices);
    final children = homeAsync.valueOrNull?.parent?.children ?? const <ParentChildDto>[];
    final selectedId = ref.watch(authControllerProvider.select((a) => a.selectedChildId)) ??
        homeAsync.valueOrNull?.parent?.selectedChildId;
    final ParentChildDto? selectedChild = children.isEmpty
        ? null
        : children.firstWhere(
            (c) => c.studentId == selectedId,
            orElse: () => children.first,
          );

    // Features switched off for the institute have no tab, card or shortcut.
    final tabs = [
      ShellTab(
        id: 'home',
        label: s.tabHome,
        icon: const Icon(Icons.home_outlined),
        selectedIcon: const Icon(Icons.home_rounded),
        page: _ParentHomeTab(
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
          page: ParentAttendanceTab(child: selectedChild),
        ),
      // Timetable, homework and results: the tab stays while any one of them is on.
      if (modules.any(ParentAcademicsTab.modules))
        ShellTab(
          id: 'academics',
          label: s.tabAcademics,
          icon: const Icon(Icons.school_outlined),
          selectedIcon: const Icon(Icons.school_rounded),
          page: ParentAcademicsTab(child: selectedChild),
        ),
      if (modules.has(InstituteModule.fees))
        ShellTab(
          id: 'fees',
          label: s.tabFees,
          icon: const Icon(Icons.payments_outlined),
          selectedIcon: const Icon(Icons.payments_rounded),
          page: ParentFeesTab(child: selectedChild),
        ),
      ShellTab(
        id: 'more',
        label: s.tabMore,
        icon: const Icon(Icons.grid_view_outlined),
        selectedIcon: const Icon(Icons.grid_view_rounded),
        page: MoreAccountTab(
          roleCode: 'PARENT',
          modules: [
            if (modules.has(InstituteModule.parentMeetings))
              MoreModule(
                icon: Icons.handshake_outlined,
                title: context.tr('Parent–teacher meetings'),
                subtitle: context.tr('Video meetings with your child’s {teachers}', {'teachers': t.teachers}),
                open: (_) => const LiveSessionsScreen(kind: LiveKind.parentMeeting),
              ),
            if (noticesOn)
              MoreModule(
                icon: Icons.campaign_outlined,
                title: context.tr('{Institute} & Child Notices', {'Institute': t.Institute}),
                subtitle: context.tr('All {institute}, {cls}, {section} & private child notices', {
                  'institute': t.institute,
                  'cls': t.cls,
                  'section': t.section,
                }),
                open: (_) => const StudentNoticesScreen(),
              ),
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
                subtitle: context.tr('Videos, PDFs and notes shared by {teachers}', {'teachers': t.teachers}),
                open: (_) => const StudentMaterialsScreen(),
              ),
            if (selectedChild != null && modules.has(InstituteModule.leaves))
              MoreModule(
                icon: Icons.event_note_outlined,
                title: context.tr('Apply / Track Leave'),
                subtitle: context.tr('Submit leave for {name}', {'name': selectedChild.fullName}),
                open: (_) => StudentLeavesScreen(childStudentId: selectedChild.studentId),
              ),
          ],
        ),
      ),
    ];
    final index = shellTabIndex(tabs, _tab);

    final title = tabs[index].id == 'home' ? context.tr('Parent Portal') : tabs[index].label;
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
        bottom: children.isEmpty
            ? null
            : PreferredSize(
                preferredSize: const Size.fromHeight(52),
                child: Padding(
                  padding: const EdgeInsets.fromLTRB(16, 0, 16, 8),
                  child: ChildSwitcherBar(
                    children: children,
                    selectedChildId: selectedChild?.studentId,
                    onSelect: (id) => ref.read(authControllerProvider.notifier).selectChild(id),
                  ),
                ),
              ),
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

class _ParentHomeTab extends ConsumerWidget {
  const _ParentHomeTab({required this.homeAsync, required this.onNavigateTab});

  final AsyncValue<MobileHomeResponse> homeAsync;

  /// Opens another tab by its id ('academics', 'fees', …).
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
        final child = data.parent?.selectedChild;
        if (child == null) {
          return EmptyStateView(
            icon: Icons.family_restroom_outlined,
            title: context.tr('No children linked yet'),
            message: context.tr(
              'Ask your {institute} admin to link your phone/email to your child’s student profile.',
              {'institute': t.institute},
            ),
          );
        }

        final kpis = <Widget>[
          if (modules.has(InstituteModule.homework))
            KpiMetricCard(
              onTap: () => onNavigateTab('academics'),
              label: context.tr('Pending Homework'),
              value: '${child.pendingHomeworkCount}',
              icon: Icons.assignment_outlined,
              accentColor: child.pendingHomeworkCount > 0 ? ClassDeskColors.amber : ClassDeskColors.emerald,
            ),
          if (modules.has(InstituteModule.marks))
            KpiMetricCard(
              onTap: () => onNavigateTab('academics'),
              label: context.tr('Latest Result'),
              value: child.latestResultPercent != null
                  ? '${child.latestResultPercent!.toStringAsFixed(1)}%'
                  : '—',
              icon: Icons.insights_rounded,
              accentColor: ClassDeskColors.violet,
            ),
          if (modules.has(InstituteModule.fees))
            KpiMetricCard(
              onTap: () => onNavigateTab('fees'),
              label: context.tr('Fee Balance · Tap to pay'),
              value: MoneyFormat.formatPaise(child.pendingFeesMinor),
              icon: Icons.account_balance_wallet_outlined,
              accentColor: child.overdueFeesMinor > 0 ? ClassDeskColors.rose : ClassDeskColors.emerald,
              caption: child.overdueFeesMinor > 0
                  ? context.tr('{amount} overdue', {'amount': MoneyFormat.formatPaise(child.overdueFeesMinor)})
                  : child.nextFeeDueDate != null
                      ? context.tr('Next due {date}', {'date': child.nextFeeDueDate})
                      : context.tr('All fees paid'),
            ),
        ];

        return RefreshIndicator(
          onRefresh: () => refreshHome(ref),
          // Keyed by child so switching children replays a calm entrance with the new data.
          child: EntranceScope(
            key: ValueKey(child.studentId),
            child: ListView(
            padding: const EdgeInsets.all(16),
            children: staggered([
              GradientHeroCard(
                badgeLabel:
                    '${child.classRoomName} · ${t.sectionLabel(child.sectionName)} · ${context.tr('Roll {n}', {'n': child.rollNumber})}',
                title: child.fullName,
                subtitle: context.tr('Viewing live {institute} summary for your selected child', {'institute': t.institute}),
                trailing: modules.has(InstituteModule.attendance)
                    ? AttendanceRing(percent: child.attendancePercent, isLow: child.isLowAttendance)
                    : null,
              ),
              if (kpis.isNotEmpty) ...[
                const SizedBox(height: 16),
                ...kpiRows(kpis),
              ],
              if (modules.has(InstituteModule.timetable)) ...[
                const SizedBox(height: 20),
                SectionHeader(title: context.tr("Child's Classes Today")),
                const SizedBox(height: 10),
                TimetableStripCard(
                  slots: child.todayClasses,
                  highlightNow: true,
                  emptyText: context.tr('No classes scheduled today for {name}.', {'name': child.fullName}),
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
