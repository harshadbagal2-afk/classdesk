/// Features the platform owner (super admin) can switch on or off for each institute — the server's
/// `InstituteModules` codes. A switched-off feature disappears from the app's tabs, cards and shortcuts,
/// and the server refuses its requests (`MODULE_DISABLED`). Home, profile, notifications and the
/// academic calendar always stay.
abstract final class InstituteModule {
  static const attendance = 'ATTENDANCE';
  static const timetable = 'TIMETABLE';
  static const homework = 'HOMEWORK';
  static const leaves = 'LEAVES';
  static const notices = 'NOTICES';
  static const materials = 'MATERIALS';
  static const marks = 'MARKS';
  static const exams = 'EXAMS';
  static const fees = 'FEES';
  static const parentMeetings = 'PARENT_MEETINGS';
  static const onlineClasses = 'ONLINE_CLASSES';
}

/// Which features are switched on for the signed-in person's institute.
class ModuleAccess {
  const ModuleAccess(Set<String> enabled) : _enabled = enabled;

  /// Everything that's on by default — before the profile is known, and with servers that don't
  /// send the list.
  const ModuleAccess.all() : _enabled = null;

  final Set<String>? _enabled;

  /// Off until the platform owner switches them on (the server's defaults too): video calls cost
  /// money per minute.
  static const offByDefault = {InstituteModule.parentMeetings, InstituteModule.onlineClasses};

  /// Whether the institute has [module] (an [InstituteModule] code) switched on.
  bool has(String module) => _enabled?.contains(module) ?? !offByDefault.contains(module);

  /// Whether at least one of [modules] is switched on.
  bool any(Iterable<String> modules) => modules.any(has);
}
