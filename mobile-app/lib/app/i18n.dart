import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../features/auth/auth_controller.dart';
import '../l10n/registry.dart';
import 'terms.dart';

/// ClassDesk translations — English, Hindi (hi) and Marathi (mr).
///
/// Write screen text in plain English and wrap it:
///   `Text(context.tr('Study Material'))`
///   `context.tr('{n} students', {'n': count})`
///   `context.tr('Add {section}', {'section': t.section})`   // t = ref.watch(termsProvider)
///
/// The English text is the key; Hindi/Marathi live in `lib/l10n/strings_*.dart` (one file per area,
/// one entry per line). Missing translations fall back to English. `context.tr` rebuilds the widget
/// when the language changes. Outside widgets (providers, async callbacks without a context) use
/// `ref.tr(...)`.
///
/// Same English word, different meaning? Add a context after "::" — it never shows in English:
///   `context.tr('P::period')` → "P" / "पीरियड" / "तास", while `context.tr('P')` can mean Present.
///
/// Check coverage with:  node tool/i18n_check.mjs
String trIn(String lang, String text, [Map<String, Object?>? vars]) {
  final dict = switch (lang) {
    'hi' => hiStrings,
    'mr' => mrStrings,
    _ => null,
  };
  final template = dict?[text] ?? _withoutContext(text);
  if (vars == null || vars.isEmpty) return template;
  return template.replaceAllMapped(RegExp(r'\{(\w+)\}'), (m) {
    final key = m.group(1)!;
    return vars.containsKey(key) ? '${vars[key]}' : m.group(0)!;
  });
}

final _featureOff = RegExp(r'^The (.+) feature is turned off for this institute\.$');

/// A message from the server in the app's language. Known messages have their own translation;
/// "The Fees and payments feature is turned off for this institute." is put together from the
/// feature's name and the [institute] word (school / institute). Video-call messages with a number
/// or a teacher / section word use [terms] (school words when it's left out). Anything else shows
/// as received.
String trServerIn(String lang, String message, {required String institute, Terms? terms}) {
  final text = message.trim();
  final off = _featureOff.firstMatch(text);
  if (off != null) {
    return trIn(lang, 'The {feature} feature is turned off for this {institute}.', {
      'feature': _featureName(lang, off.group(1)!),
      'institute': institute,
    });
  }
  final t = terms ?? Terms.of(null, lang);
  for (final (pattern, build) in _liveRules) {
    final m = pattern.firstMatch(text);
    if (m != null) return build(lang, m, t);
  }
  return trIn(lang, message);
}

typedef _Rule = (RegExp, String Function(String lang, RegExpMatch m, Terms t));

/// Video-call messages whose words or numbers vary (same list as admin-web's serverMessages.ts).
final List<_Rule> _liveRules = [
  (
    RegExp(r'^Only teachers and admins can book parent meetings\.$'),
    (lang, m, t) => trIn(lang, 'Only {teachers} and admins can book parent meetings.', {'teachers': t.teachers}),
  ),
  (
    RegExp(r'^Only teachers and admins can hold online classes\.$'),
    (lang, m, t) => trIn(lang, 'Only {teachers} and admins can hold online classes.', {'teachers': t.teachers}),
  ),
  (
    RegExp(r'^You can only book meetings about students in your classes\.$'),
    (lang, m, t) => trIn(lang, 'You can only book meetings about students in your {sections}.', {'sections': t.sections}),
  ),
  (
    RegExp(r'^You can only hold online classes for the classes and subjects you teach\.$'),
    (lang, m, t) =>
        trIn(lang, 'You can only hold online classes for the {sections} and subjects you teach.', {'sections': t.sections}),
  ),
  (
    RegExp(r"^The (meeting|class) hasn't started yet\. The Join button turns on when the teacher starts it\.$"),
    (lang, m, t) => m.group(1) == 'meeting'
        ? trIn(lang, 'The meeting hasn’t started yet. The Join button turns on when it starts.')
        : trIn(lang, 'The class hasn’t started yet. The Join button turns on when the {teacher} starts it.', {'teacher': t.teacher}),
  ),
  (
    RegExp(r"^It's too early to start\. You can start (\d+) minutes before the start time\.$"),
    (lang, m, t) => trIn(lang, 'It’s too early to start. You can start up to {n} minutes before the start time.', {'n': m.group(1)}),
  ),
  (
    RegExp(r'^Choose a date within the next (\d+) days\.$'),
    (lang, m, t) => trIn(lang, 'Choose a date within the next {n} days.', {'n': m.group(1)}),
  ),
  (
    RegExp(r'^A (meeting|class) can last from (\d+) to (\d+) minutes\.$'),
    (lang, m, t) => m.group(1) == 'meeting'
        ? trIn(lang, 'A meeting can last from {min} to {max} minutes.', {'min': m.group(2), 'max': m.group(3)})
        : trIn(lang, 'A class can last from {min} to {max} minutes.', {'min': m.group(2), 'max': m.group(3)}),
  ),
  (
    RegExp(r'^Choose the class and subject\.$'),
    (lang, m, t) => trIn(lang, 'Choose the {section} and subject.', {'section': t.section}),
  ),
  (
    RegExp(r'^Keep the title under (\d+) characters\.$'),
    (lang, m, t) => trIn(lang, 'Keep the title under {n} characters.', {'n': m.group(1)}),
  ),
  (
    RegExp(r'^Keep the notes under (\d+) characters\.$'),
    (lang, m, t) => trIn(lang, 'Keep the notes under {n} characters.', {'n': m.group(1)}),
  ),
  (
    RegExp(r'^Keep the reason under (\d+) characters\.$'),
    (lang, m, t) => trIn(lang, 'Keep the reason under {n} characters.', {'n': m.group(1)}),
  ),
  (
    RegExp(r'^Set up the current academic year first\.$'),
    (lang, m, t) => trIn(lang, 'Set up the current {academicYear} first.', {'academicYear': t.academicYear}),
  ),
];

/// The server's English feature name → the app's name for it, translated.
String _featureName(String lang, String serverName) => switch (serverName) {
      'Attendance' => trIn(lang, 'Attendance'),
      'Timetable' => trIn(lang, 'Timetable'),
      'Homework' => trIn(lang, 'Homework'),
      'Leave requests' => trIn(lang, 'Leave Requests'),
      'Notices' => trIn(lang, 'Notices'),
      'Study material' => trIn(lang, 'Study Material'),
      'Marks and results' => trIn(lang, 'Marks & Results'),
      'Online exams' => trIn(lang, 'Online Exams'),
      'Fees and payments' => trIn(lang, 'Fees & Payments'),
      'Parent-teacher meetings' => trIn(lang, 'Parent–teacher meetings'),
      'Online classes' => trIn(lang, 'Online classes'),
      _ => serverName,
    };

/// "P::period" → "P" (the part after "::" only tells translations apart).
String _withoutContext(String text) {
  final i = text.indexOf('::');
  return i > 0 ? text.substring(0, i) : text;
}

extension TrContext on BuildContext {
  /// Translate English UI text into the app's current language.
  String tr(String text, [Map<String, Object?>? vars]) =>
      trIn(Localizations.localeOf(this).languageCode, text, vars);
}

extension TrRef on WidgetRef {
  /// Same as `context.tr`, for code that has a `ref` but no `BuildContext` handy.
  String tr(String text, [Map<String, Object?>? vars]) => trIn(read(localeProvider).languageCode, text, vars);
}

extension TrProviderRef on Ref {
  /// Translation inside providers/controllers.
  String tr(String text, [Map<String, Object?>? vars]) => trIn(read(localeProvider).languageCode, text, vars);
}
