import 'package:classdesk_mobile/app/i18n.dart';
import 'package:classdesk_mobile/app/l10n.dart';
import 'package:classdesk_mobile/core/models/auth_models.dart';
import 'package:classdesk_mobile/core/models/institute_modules.dart';
import 'package:classdesk_mobile/core/models/mobile_models.dart';
import 'package:classdesk_mobile/core/notifications/push_service.dart';
import 'package:classdesk_mobile/l10n/registry.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  test('Switched-off features come from the profile; everything is on when the server does not say', () {
    final user = UserSummary.fromJson({
      'id': 'u1',
      'enabledModules': ['ATTENDANCE', 'FEES'],
    });
    expect(user.enabledModules, ['ATTENDANCE', 'FEES']);

    final access = ModuleAccess(user.enabledModules!.toSet());
    expect(access.has(InstituteModule.fees), isTrue);
    expect(access.has(InstituteModule.homework), isFalse);
    expect(access.any([InstituteModule.homework, InstituteModule.attendance]), isTrue);
    expect(access.any([InstituteModule.homework, InstituteModule.exams]), isFalse);

    expect(UserSummary.fromJson({'id': 'u2'}).enabledModules, isNull);
    expect(const ModuleAccess.all().has(InstituteModule.homework), isTrue);
  });

  test('The server says a feature is turned off: the message reads naturally in every language', () {
    const message = 'The Fees and payments feature is turned off for this institute.';
    expect(
      trServerIn('en', message, institute: 'school'),
      'The Fees & Payments feature is turned off for this school.',
    );
    expect(
      trServerIn('hi', message, institute: 'स्कूल'),
      'इस स्कूल के लिए ${hiStrings['Fees & Payments']} सुविधा बंद है।',
    );
    expect(
      trServerIn('mr', message, institute: 'शाळा'),
      '${mrStrings['Fees & Payments']} ही सुविधा या शाळा खात्यासाठी बंद केली आहे.',
    );
    // Other messages are translated as before, or shown as received.
    expect(trServerIn('en', 'Something else.', institute: 'school'), 'Something else.');
  });

  test('MoneyFormat formats integer paise in INR accurately', () {
    expect(MoneyFormat.formatPaise(0), '₹0');
    expect(MoneyFormat.formatPaise(500000), '₹5,000');
    expect(MoneyFormat.formatPaise(12345650), '₹1,23,456.50');
    expect(MoneyFormat.formatPaise(-25000), '-₹250');
  });

  test('AppStrings returns localized labels for en, hi, mr', () {
    expect(AppStrings(const Locale('en')).roleLabel('TEACHER'), 'Teacher');
    expect(AppStrings(const Locale('hi')).roleLabel('TEACHER'), 'शिक्षक');
    expect(AppStrings(const Locale('mr')).roleLabel('STUDENT'), 'विद्यार्थी');
  });

  test('PushDeepLink parses FCM data payloads cleanly', () {
    final fee = PushDeepLink.fromData({'type': 'invoice', 'entityId': 'inv-1'});
    expect(fee.type, PushTargetType.fee);
    expect(fee.entityId, 'inv-1');

    final exam = PushDeepLink.fromData({'category': 'exam', 'id': 'ex-9'});
    expect(exam.type, PushTargetType.exam);
    expect(exam.entityId, 'ex-9');
  });

  test('TimetableWeek matches each weekday to its next date, today included (same rule as the server)', () {
    final thursday = DateTime(2026, 12, 24, 15, 30);
    expect(TimetableWeek.dateFor('Thursday', now: thursday), DateTime(2026, 12, 24));
    expect(TimetableWeek.dateFor('Friday', now: thursday), DateTime(2026, 12, 25));
    expect(TimetableWeek.dateFor('monday', now: thursday), DateTime(2026, 12, 28));
    expect(TimetableWeek.dateFor('Wednesday', now: thursday), DateTime(2026, 12, 30));
    // Rolls over the month and year.
    expect(TimetableWeek.dateFor('Monday', now: DateTime(2026, 12, 31)), DateTime(2027, 1, 4));
    expect(TimetableWeek.dateFor('Sunday', now: DateTime(2026, 12, 27)), DateTime(2026, 12, 27));
    expect(TimetableWeek.dateFor('Someday', now: thursday), isNull);
  });
}
