import 'package:flutter/material.dart';

/// Localization catalog supporting English (`en`), Hindi (`hi`), and Marathi (`mr`).
class AppStrings {
  AppStrings(this.locale);

  final Locale locale;

  static const List<Locale> supportedLocales = [
    Locale('en'),
    Locale('hi'),
    Locale('mr'),
  ];

  static String languageLabel(String code) => switch (code) {
        'hi' => 'हिन्दी (Hindi)',
        'mr' => 'मराठी (Marathi)',
        _ => 'English',
      };

  String _pick(String en, String hi, String mr) => switch (locale.languageCode) {
        'hi' => hi,
        'mr' => mr,
        _ => en,
      };

  String get appName => 'ClassDesk';
  String get tagline => _pick(
        'Smart Class Management',
        'स्मार्ट क्लास प्रबंधन',
        'स्मार्ट वर्ग व्यवस्थापन',
      );

  // Auth
  String get signIn => _pick('Sign In', 'साइन इन करें', 'साइन इन करा');
  String get emailOrPhone => _pick('Email or Phone Number', 'ईमेल या फ़ोन नंबर', 'ईमेल किंवा फोन नंबर');
  String get password => _pick('Password', 'पासवर्ड', 'पासवर्ड');
  String get forgotPassword => _pick('Forgot password?', 'पासवर्ड भूल गए?', 'पासवर्ड विसरलात?');
  String get changePassword => _pick('Change Password', 'पासवर्ड बदलें', 'पासवर्ड बदला');
  String get signOut => _pick('Sign Out', 'साइन आउट', 'साइन आउट');
  String get signOutAll => _pick('Sign Out on All Devices', 'सभी डिवाइस से साइन आउट', 'सर्व डिव्हाइसवरून साइन आउट');

  // Navigation tabs
  String get tabHome => _pick('Home', 'होम', 'होम');
  String get tabTimetable => _pick('Timetable', 'समय-सारणी', 'वेळापत्रक');
  String get tabAttendance => _pick('Attendance', 'उपस्थिति', 'हजेरी');
  String get tabHomework => _pick('Homework', 'गृहकार्य', 'गृहपाठ');
  String get tabExams => _pick('Exams', 'परीक्षा', 'परीक्षा');
  String get tabAcademics => _pick('Academics', 'अकादमिक', 'शैक्षणिक');
  String get tabFees => _pick('Fees', 'फ़ीस', 'फी');
  String get tabApprovals => _pick('Approvals', 'मंज़ूरी', 'मंजुरी');
  String get tabDirectory => _pick('Directory', 'खोजें', 'निर्देशिका');
  String get tabAlerts => _pick('Alerts', 'अलर्ट', 'सूचना');
  String get tabMore => _pick('More', 'अधिक', 'इतर');

  // Common labels
  String get notifications => _pick('Notification Center', 'सूचना केंद्र', 'सूचना केंद्र');
  String get notices => _pick('Notices & Calendar', 'सूचनाएं और कैलेंडर', 'सूचना व कॅलेंडर');
  String get retry => _pick('Try Again', 'पुनः प्रयास करें', 'पुन्हा प्रयत्न करा');
  String get cancel => _pick('Cancel', 'रद्द करें', 'रद्द करा');
  String get save => _pick('Save', 'सहेजें', 'जतन करा');
  String get approve => _pick('Approve', 'मंज़ूर करें', 'मंजूर करा');
  String get reject => _pick('Reject', 'अस्वीकार करें', 'नाकारा');
  String get todayClasses => _pick("Today's Classes", 'आज की कक्षाएं', 'आजचे तास');
  String get pendingHomework => _pick('Pending Homework', 'लंबित गृहकार्य', 'प्रलंबित गृहपाठ');
  String get pendingFees => _pick('Pending Fees', 'बकाया फ़ीस', 'थकीत फी');
  String get results => _pick('Results & Report Cards', 'परिणाम और रिपोर्ट कार्ड', 'निकाल व प्रगतीपत्रक');
  String get leaveRequests => _pick('Leave Requests', 'अवकाश आवेदन', 'रजेचे अर्ज');
  String get studyMaterial => _pick('Study Material', 'अध्ययन सामग्री', 'अभ्यास साहित्य');

  // Roles — pass `coaching: true` for coaching institutes (TEACHER shows as "Faculty").
  String roleLabel(String role, {bool coaching = false}) => switch (role.toUpperCase()) {
        'ADMIN' || 'SUPER_ADMIN' => _pick('Admin', 'एडमिन', 'प्रशासक'),
        'TEACHER' when coaching => _pick('Faculty', 'फ़ैकल्टी', 'फॅकल्टी'),
        'TEACHER' => _pick('Teacher', 'शिक्षक', 'शिक्षक'),
        'PARENT' => _pick('Parent', 'अभिभावक', 'पालक'),
        'STUDENT' => _pick('Student', 'छात्र', 'विद्यार्थी'),
        'ACCOUNTANT' => _pick('Accountant', 'लेखाकार', 'लेखापाल'),
        _ => role,
      };
}
