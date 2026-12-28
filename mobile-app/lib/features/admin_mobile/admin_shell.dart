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
import 'admin_tabs.dart';
import 'admin_tools_screens.dart';

class AdminShell extends ConsumerStatefulWidget {
  const AdminShell({super.key});

  @override
  ConsumerState<AdminShell> createState() => _AdminShellState();
}

class _AdminShellState extends ConsumerState<AdminShell> {
  String _tab = 'home';

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final t = ref.watch(termsProvider);
    final modules = ref.watch(moduleAccessProvider);
    final homeAsync = ref.watch(mobileHomeProvider);
    final badgeCount = homeAsync.valueOrNull?.admin?.pendingApprovals.total ?? 0;

    Widget approvalIcon(IconData icon) => badgeCount > 0
        ? Badge(label: Text('$badgeCount'), child: Icon(icon))
        : Icon(icon);

    // Features switched off for the institute have no tab, card or shortcut.
    final tabs = [
      ShellTab(
        id: 'home',
        label: s.tabHome,
        icon: const Icon(Icons.dashboard_outlined),
        selectedIcon: const Icon(Icons.dashboard_rounded),
        page: _AdminHomeTab(
          homeAsync: homeAsync,
          onNavigateTab: (tab) => setState(() => _tab = tab),
        ),
      ),
      // Discounts and refunds, online exams, leave requests: the tab stays while any one of them is on.
      if (modules.any(AdminApprovalsTab.modules))
        ShellTab(
          id: 'approvals',
          label: s.tabApprovals,
          icon: approvalIcon(Icons.approval_outlined),
          selectedIcon: approvalIcon(Icons.approval_rounded),
          page: const AdminApprovalsTab(),
        ),
      ShellTab(
        id: 'directory',
        label: s.tabDirectory,
        icon: const Icon(Icons.search_rounded),
        selectedIcon: const Icon(Icons.manage_search_rounded),
        page: const AdminDirectoryTab(),
      ),
      // Low attendance, fee defaulters, period changes: likewise.
      if (modules.any(AdminAlertsTab.modules))
        ShellTab(
          id: 'alerts',
          label: s.tabAlerts,
          icon: const Icon(Icons.warning_amber_outlined),
          selectedIcon: const Icon(Icons.warning_amber_rounded),
          page: const AdminAlertsTab(),
        ),
      ShellTab(
        id: 'more',
        label: s.tabMore,
        icon: const Icon(Icons.grid_view_outlined),
        selectedIcon: const Icon(Icons.grid_view_rounded),
        page: MoreAccountTab(
          roleCode: 'ADMIN',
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
            if (modules.has(InstituteModule.notices))
              MoreModule(
                icon: Icons.campaign_outlined,
                title: context.tr('Broadcast {Institute} Notice', {'Institute': t.Institute}),
                subtitle: context.tr('Send notices to All, Roles, or {Institute} groups', {'Institute': t.Institute}),
                open: (_) => const AdminBroadcastNoticeScreen(),
              ),
            if (modules.has(InstituteModule.fees))
              MoreModule(
                icon: Icons.receipt_long_outlined,
                title: context.tr('Fee Collection Snapshot'),
                subtitle: context.tr('Summary metrics + Share PDF/Excel reports'),
                open: (_) => const AdminFeeReportScreen(),
              ),
            MoreModule(
              icon: Icons.history_rounded,
              title: context.tr('Audit Log Viewer'),
              subtitle: context.tr('Track every sensitive academic & financial action'),
              open: (_) => const AdminAuditLogScreen(),
            ),
          ],
        ),
      ),
    ];
    final index = shellTabIndex(tabs, _tab);

    final title = tabs[index].id == 'home' ? context.tr('Admin Pocket Console') : tabs[index].label;
    return Scaffold(
      appBar: AppBar(
        title: SoftSwitcher(child: Text(title, key: ValueKey(title))),
        actions: [
          IconButton(
            tooltip: s.notifications,
            onPressed: () => Navigator.of(context).push(
              MaterialPageRoute<void>(builder: (_) => const NotificationCenterScreen()),
            ),
            icon: const Icon(Icons.notifications_outlined),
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

class _AdminHomeTab extends ConsumerWidget {
  const _AdminHomeTab({required this.homeAsync, required this.onNavigateTab});

  final AsyncValue<MobileHomeResponse> homeAsync;

  /// Opens another tab by its id ('approvals', 'alerts', …).
  final ValueChanged<String> onNavigateTab;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final t = ref.watch(termsProvider);
    final modules = ref.watch(moduleAccessProvider);
    return homeAsync.when(
      loading: () => const HomeSkeleton(kpiRows: 2, listItems: 2),
      error: (err, _) => ErrorStateView(
        message: err.toString(),
        onRetry: () => ref.invalidate(mobileHomeProvider),
      ),
      data: (data) {
        final a = data.admin;
        if (a == null) {
          return EmptyStateView(
            icon: Icons.admin_panel_settings_outlined,
            title: context.tr('Admin metrics unavailable'),
            message: context.tr('Pull to refresh or check your backend API status.'),
          );
        }

        final ap = a.pendingApprovals;
        final feesOn = modules.has(InstituteModule.fees);
        final attendanceOn = modules.has(InstituteModule.attendance);
        final kpis = <Widget>[
          if (feesOn) ...[
            KpiMetricCard(
              onTap: () => Navigator.of(context).push(
                MaterialPageRoute<void>(builder: (_) => const AdminFeeReportScreen()),
              ),
              label: context.tr('Collected (Month)'),
              value: MoneyFormat.formatPaise(a.feesCollectedMonthMinor),
              icon: Icons.trending_up_rounded,
              accentColor: ClassDeskColors.emerald,
            ),
            KpiMetricCard(
              onTap: () => onNavigateTab('alerts'),
              label: context.tr('Overdue Fees'),
              value: MoneyFormat.formatPaise(a.feesOverdueMinor),
              icon: Icons.account_balance_wallet_outlined,
              accentColor: ClassDeskColors.rose,
              caption: context.tr('{amount} total pending', {'amount': MoneyFormat.formatPaise(a.feesPendingMinor)}),
            ),
          ],
          if (attendanceOn)
            KpiMetricCard(
              onTap: () => onNavigateTab('alerts'),
              label: context.tr('Low Attendance (<75%)'),
              value: '${a.lowAttendanceStudentCount}',
              icon: Icons.warning_amber_rounded,
              accentColor: ClassDeskColors.amber,
            ),
          if (modules.has(InstituteModule.timetable))
            KpiMetricCard(
              onTap: () => onNavigateTab('alerts'),
              label: context.tr('Substitutions Today'),
              value: '${a.todaySubstitutionsCount}',
              icon: Icons.swap_horiz_rounded,
              accentColor: ClassDeskColors.cyan,
              caption: a.todayCancelledPeriodsCount > 0
                  ? context.tr('{n} cancelled', {'n': a.todayCancelledPeriodsCount})
                  : null,
            ),
        ];
        final approvalRows = <Widget>[
          if (feesOn) ...[
            _ApprovalRow(label: context.tr('Concession / Discount Requests'), count: ap.pendingDiscounts, color: ClassDeskColors.indigoLight, onTap: () => onNavigateTab('approvals')),
            _ApprovalRow(label: context.tr('Fee Refund Requests'), count: ap.pendingRefunds, color: ClassDeskColors.rose, onTap: () => onNavigateTab('approvals')),
          ],
          if (modules.has(InstituteModule.exams))
            _ApprovalRow(label: context.tr('Online Exams Pending Approval'), count: ap.pendingExams, color: ClassDeskColors.violet, onTap: () => onNavigateTab('approvals')),
          if (modules.has(InstituteModule.leaves))
            _ApprovalRow(label: context.tr('Pending Leave Requests'), count: ap.pendingLeaves, color: ClassDeskColors.amber, onTap: () => onNavigateTab('approvals')),
        ];

        return RefreshIndicator(
          onRefresh: () => refreshHome(ref),
          child: EntranceScope(
            child: ListView(
            padding: const EdgeInsets.all(16),
            children: staggered([
              GradientHeroCard(
                badgeLabel: data.academicYearName != null
                    ? context.tr('Active {AcademicYear} {name}', {'AcademicYear': t.AcademicYear, 'name': data.academicYearName})
                    : context.tr('Executive Pulse'),
                title: context.tr('Campus Snapshot'),
                subtitle: context.tr('{active} active of {total} students', {'active': a.activeStudents, 'total': a.totalStudents}),
                trailing: attendanceOn
                    ? AttendanceRing(
                        percent: a.todayAttendancePercent,
                        isLow: a.todayAttendancePercent > 0 && a.todayAttendancePercent < 75,
                      )
                    : null,
              ),
              if (kpis.isNotEmpty) ...[
                const SizedBox(height: 16),
                ...kpiRows(kpis),
              ],
              const SizedBox(height: 14),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  if (modules.has(InstituteModule.notices))
                    QuickActionChip(
                      icon: Icons.campaign_outlined,
                      label: context.tr('Broadcast Notice'),
                      onPressed: () => Navigator.of(context).push(
                        MaterialPageRoute<void>(builder: (_) => const AdminBroadcastNoticeScreen()),
                      ),
                    ),
                  QuickActionChip(
                    icon: Icons.history_rounded,
                    label: context.tr('Audit Log'),
                    onPressed: () => Navigator.of(context).push(
                      MaterialPageRoute<void>(builder: (_) => const AdminAuditLogScreen()),
                    ),
                  ),
                ],
              ),
              if (approvalRows.isNotEmpty) ...[
                const SizedBox(height: 20),
                SectionHeader(
                  title: context.tr('Pending Approvals'),
                  subtitle: context.tr('Tap any row to open the Approvals queue'),
                ),
                const SizedBox(height: 10),
                SurfaceCard(
                  child: Column(
                    children: [
                      for (var i = 0; i < approvalRows.length; i++) ...[
                        if (i > 0) const Divider(height: 1),
                        approvalRows[i],
                      ],
                    ],
                  ),
                ),
              ],
              const SizedBox(height: 14),
              Card(
                color: ClassDeskColors.indigo.withValues(alpha: 0.08),
                child: Padding(
                  padding: const EdgeInsets.all(14),
                  child: Row(
                    children: [
                      const Icon(Icons.desktop_windows_rounded, color: ClassDeskColors.indigoLight),
                      const SizedBox(width: 12),
                      Expanded(
                        child: Text(
                          context.tr(
                            'Advanced setup (Excel bulk import, timetable clash builder, fee structures & {institute} settings) is available on ClassDesk Admin Web.',
                            {'institute': t.institute},
                          ),
                          style: const TextStyle(fontSize: 12.5),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ]),
            ),
          ),
        );
      },
    );
  }
}

class _ApprovalRow extends StatelessWidget {
  const _ApprovalRow({
    required this.label,
    required this.count,
    required this.color,
    required this.onTap,
  });

  final String label;
  final int count;
  final Color color;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return ListTile(
      onTap: onTap,
      title: Text(label, style: const TextStyle(fontSize: 14)),
      trailing: StatusPill(
        label: context.tr('{n} pending', {'n': count}),
        color: count > 0 ? color : ClassDeskColors.emerald,
      ),
    );
  }
}
