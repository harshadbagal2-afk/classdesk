import 'dart:async';
import 'package:flutter/services.dart';

/// Platform-channel bridge for exam anti-cheating controls.
///
/// Android: toggles `WindowManager.LayoutParams.FLAG_SECURE` in `MainActivity.kt`
///          to block screenshots and screen recording.
/// iOS: listens for `UIApplication.userDidTakeScreenshotNotification` and
///      `UIScreen.capturedDidChangeNotification` in `AppDelegate.swift`.
///      (iOS does not expose a public OS API to block screenshots, so violations
///      are detected and logged immediately to the server.)
///
/// If the native channel is not registered yet (e.g. before adding the snippet
/// after `flutter create`), calls degrade gracefully without crashing the exam.
class ExamSecurity {
  ExamSecurity._();

  static const MethodChannel _channel = MethodChannel('school.classdesk/exam_security');
  static const EventChannel _events = EventChannel('school.classdesk/exam_security_events');

  static Future<void> enableSecureScreen() async {
    try {
      await _channel.invokeMethod<void>('enableSecureScreen');
    } on MissingPluginException {
      // Native snippet not yet installed — safe no-op.
    } catch (_) {}
  }

  static Future<void> disableSecureScreen() async {
    try {
      await _channel.invokeMethod<void>('disableSecureScreen');
    } on MissingPluginException {
      // Native snippet not yet installed — safe no-op.
    } catch (_) {}
  }

  /// Emits `'Screenshot'` or `'ScreenRecording'` strings when iOS detects capture.
  static Stream<String> get captureViolations {
    try {
      return _events.receiveBroadcastStream().map((e) => e.toString()).handleError((_) {});
    } catch (_) {
      return const Stream<String>.empty();
    }
  }
}
