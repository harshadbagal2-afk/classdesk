// ignore_for_file: non_constant_identifier_names

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../features/auth/auth_controller.dart';

/// Words that differ between schools and coaching classes (used by [Terms.count]).
enum TermKey { institute, cls, section, teacher, classTeacher, academicYear, reportCard }

/// Institute-aware wording. ClassDesk serves Indian schools and coaching classes with the same
/// features — only the words differ:
///
///   School:   class · section · teacher · class teacher · academic year · report card
///   Coaching: course · batch · faculty · batch in-charge · session · progress report
///
/// Words also follow the app language (English / Hindi / Marathi). Use `ref.watch(termsProvider)`
/// in widgets and put terms into translated text with placeholders:
///   `context.tr('Add {section}', {'section': t.section})`  →  "Add batch" / "बैच जोड़ें" / "बॅच जोडा"
/// Keep this file in sync with admin-web/src/lib/terms.ts.
class Terms {
  const Terms._(this.isCoaching, this.lang);

  final bool isCoaching;

  /// 'en', 'hi' or 'mr'.
  final String lang;

  static const Terms school = Terms._(false, 'en');
  static const Terms coaching = Terms._(true, 'en');

  /// `"Coaching"` → coaching terms; `"School"`, null or anything unknown → school terms.
  static Terms of(String? instituteType, [String lang = 'en']) =>
      Terms._(instituteType == 'Coaching', (lang == 'hi' || lang == 'mr') ? lang : 'en');

  static String _cap(String s) => s.isEmpty ? s : '${s[0].toUpperCase()}${s.substring(1)}';

  // [one, many] per language → school / coaching.
  static const Map<String, Map<TermKey, List<String>>> _school = {
    'en': {
      TermKey.institute: ['school', 'schools'],
      TermKey.cls: ['class', 'classes'],
      TermKey.section: ['section', 'sections'],
      TermKey.teacher: ['teacher', 'teachers'],
      TermKey.classTeacher: ['class teacher', 'class teachers'],
      TermKey.academicYear: ['academic year', 'academic years'],
      TermKey.reportCard: ['report card', 'report cards'],
    },
    'hi': {
      TermKey.institute: ['स्कूल', 'स्कूल'],
      TermKey.cls: ['कक्षा', 'कक्षाएँ'],
      TermKey.section: ['सेक्शन', 'सेक्शन'],
      TermKey.teacher: ['शिक्षक', 'शिक्षक'],
      TermKey.classTeacher: ['कक्षा शिक्षक', 'कक्षा शिक्षक'],
      TermKey.academicYear: ['शैक्षणिक वर्ष', 'शैक्षणिक वर्ष'],
      TermKey.reportCard: ['रिपोर्ट कार्ड', 'रिपोर्ट कार्ड'],
    },
    'mr': {
      TermKey.institute: ['शाळा', 'शाळा'],
      TermKey.cls: ['इयत्ता', 'इयत्ता'],
      TermKey.section: ['तुकडी', 'तुकड्या'],
      TermKey.teacher: ['शिक्षक', 'शिक्षक'],
      TermKey.classTeacher: ['वर्गशिक्षक', 'वर्गशिक्षक'],
      TermKey.academicYear: ['शैक्षणिक वर्ष', 'शैक्षणिक वर्षे'],
      TermKey.reportCard: ['प्रगतीपुस्तक', 'प्रगतीपुस्तके'],
    },
  };

  static const Map<String, Map<TermKey, List<String>>> _coaching = {
    'en': {
      TermKey.institute: ['institute', 'institutes'],
      TermKey.cls: ['course', 'courses'],
      TermKey.section: ['batch', 'batches'],
      // Indian coaching usage: "our faculty", "Physics faculty", "3 faculty".
      TermKey.teacher: ['faculty', 'faculty'],
      TermKey.classTeacher: ['batch in-charge', 'batch in-charges'],
      TermKey.academicYear: ['session', 'sessions'],
      TermKey.reportCard: ['progress report', 'progress reports'],
    },
    'hi': {
      TermKey.institute: ['संस्थान', 'संस्थान'],
      TermKey.cls: ['कोर्स', 'कोर्स'],
      TermKey.section: ['बैच', 'बैच'],
      TermKey.teacher: ['फ़ैकल्टी', 'फ़ैकल्टी'],
      TermKey.classTeacher: ['बैच प्रभारी', 'बैच प्रभारी'],
      TermKey.academicYear: ['सत्र', 'सत्र'],
      TermKey.reportCard: ['प्रगति रिपोर्ट', 'प्रगति रिपोर्ट'],
    },
    'mr': {
      TermKey.institute: ['संस्था', 'संस्था'],
      TermKey.cls: ['कोर्स', 'कोर्सेस'],
      TermKey.section: ['बॅच', 'बॅचेस'],
      TermKey.teacher: ['फॅकल्टी', 'फॅकल्टी'],
      TermKey.classTeacher: ['बॅच प्रमुख', 'बॅच प्रमुख'],
      TermKey.academicYear: ['सत्र', 'सत्रे'],
      TermKey.reportCard: ['प्रगती अहवाल', 'प्रगती अहवाल'],
    },
  };

  List<String> _word(TermKey key) => (isCoaching ? _coaching : _school)[lang]![key]!;
  String _one(TermKey key) => _word(key)[0];
  String _many(TermKey key) => _word(key)[1];

  /// "school" / "institute"
  String get institute => _one(TermKey.institute);
  String get Institute => _cap(institute);
  String get institutes => _many(TermKey.institute);
  String get Institutes => _cap(institutes);

  /// "class" / "course" — `cls` because `class` is a reserved word.
  String get cls => _one(TermKey.cls);
  String get Cls => _cap(cls);
  String get classes => _many(TermKey.cls);
  String get Classes => _cap(classes);

  /// "section" / "batch"
  String get section => _one(TermKey.section);
  String get Section => _cap(section);
  String get sections => _many(TermKey.section);
  String get Sections => _cap(sections);

  /// "teacher" / "faculty"
  String get teacher => _one(TermKey.teacher);
  String get Teacher => _cap(teacher);
  String get teachers => _many(TermKey.teacher);
  String get Teachers => _cap(teachers);

  /// "class teacher" / "batch in-charge"
  String get classTeacher => _one(TermKey.classTeacher);
  String get ClassTeacher => _cap(classTeacher);
  String get classTeachers => _many(TermKey.classTeacher);
  String get ClassTeachers => _cap(classTeachers);

  /// "academic year" / "session"
  String get academicYear => _one(TermKey.academicYear);
  String get AcademicYear => _cap(academicYear);
  String get academicYears => _many(TermKey.academicYear);
  String get AcademicYears => _cap(academicYears);

  /// "report card" / "progress report"
  String get reportCard => _one(TermKey.reportCard);
  String get ReportCard => _cap(reportCard);
  String get reportCards => _many(TermKey.reportCard);
  String get ReportCards => _cap(reportCards);

  /// Counted phrases: `count(3, TermKey.section)` → "3 batches"; `count(1, TermKey.teacher)` → "1 faculty".
  String count(int n, TermKey key) => '$n ${n == 1 ? _one(key) : _many(key)}';

  /// A section/batch name for display: short codes get the word ("A" → "Section A" / "Batch A"),
  /// names that already say it or are descriptive stay as typed ("Batch A", "Morning JEE").
  String sectionLabel(String name) {
    final n = name.trim();
    if (n.isEmpty) return Section;
    final lower = n.toLowerCase();
    if (n.length > 3 || lower.contains('section') || lower.contains('batch') || lower.contains('div')) {
      return n;
    }
    return '$Section $n';
  }
}

/// Terms for the signed-in user's institute in the current app language
/// (school wording when signed out or for super admins).
final termsProvider = Provider<Terms>(
  (ref) => Terms.of(
    ref.watch(authControllerProvider).user?.instituteType,
    ref.watch(localeProvider).languageCode,
  ),
);
