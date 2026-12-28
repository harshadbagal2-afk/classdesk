# ClassDesk Mobile — Release & Integration Checklist

This guide covers every step to take the Flutter app in `/mobile-app` from source scaffold to signed **Android (`.aab`/`.apk`)** and **iOS (TestFlight/App Store)** builds once Flutter SDK and external accounts are ready.

---

## 1. Local Toolchain Setup (Windows)

1. Install **Android Studio** → complete the Setup Wizard (downloads Android SDK, Emulator, `adb`, and bundled JDK).
2. Install **Flutter SDK** to `C:\src\flutter` → add `C:\src\flutter\bin` to `PATH`.
3. Run `flutter doctor` in PowerShell and resolve any flagged items.
4. Generate native platform folders without overwriting `lib/` or `pubspec.yaml`:

```powershell
cd "c:\harshad\harshad new project\class-management\mobile-app"
flutter create . --org school.classdesk --project-name classdesk_mobile --platforms android,ios
flutter pub get
flutter analyze
flutter run
```

---

## 2. Native Exam Anti-Cheat Snippets (`ExamSecurity`)

`lib/core/security/exam_security.dart` degrades safely until these snippets are wired after `flutter create .`:

### Android — `android/app/src/main/kotlin/school/classdesk/classdesk_mobile/MainActivity.kt`
```kotlin
package school.classdesk.classdesk_mobile

import android.view.WindowManager
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

class MainActivity : FlutterActivity() {
    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "school.classdesk/exam_security")
            .setMethodCallHandler { call, result ->
                when (call.method) {
                    "enableSecureScreen" -> {
                        window.addFlags(WindowManager.LayoutParams.FLAG_SECURE)
                        result.success(null)
                    }
                    "disableSecureScreen" -> {
                        window.clearFlags(WindowManager.LayoutParams.FLAG_SECURE)
                        result.success(null)
                    }
                    else -> result.notImplemented()
                }
            }
    }
}
```

### iOS — `ios/Runner/AppDelegate.swift`
Register `FlutterEventChannel(name: "school.classdesk/exam_security_events", ...)` emitting `"Screenshot"` on `UIApplication.userDidTakeScreenshotNotification` and `"ScreenRecording"` on `UIScreen.capturedDidChangeNotification`. *(iOS does not offer a public OS API to block screenshots; violations are detected and logged immediately to the server.)*

---

## 3. Live Cashfree Integration (Sandbox → Production)

1. Add `flutter_cashfree_pg_sdk` to `mobile-app/pubspec.yaml`.
2. On the `.NET 11` backend, implement `CashfreePaymentGatewayService : IPaymentGatewayService` (`Payments:Provider = "Cashfree"`), returning `payment_session_id`, verifying orders server-side via Cashfree REST API, and validating `x-webhook-signature` + `x-webhook-timestamp`.
3. Swap `CashfreeSandboxLauncher` in `lib/features/student/student_providers.dart` with your `CashfreePaymentLauncher` calling `CFPaymentGatewayService.doPayment(...)`.
4. Never trust client-side payment status or client-supplied amounts.

---

## 4. Firebase Cloud Messaging (Push Notifications)

1. Create a Firebase project → register Android (`school.classdesk.classdesk_mobile`) and iOS apps.
2. Place `google-services.json` in `android/app/` and `GoogleService-Info.plist` in `ios/Runner/`.
3. Add `firebase_core` and `firebase_messaging` to `pubspec.yaml`.
4. Wire `PushNotificationBridge.registerDeviceToken` on sign-in, `unregisterDeviceToken` on logout, and `PushDeepLink.fromData` in `onMessageOpenedApp`.

---

## 5. Optional Live Plugins

- **Camera QR Scanner**: add `mobile_scanner` to `pubspec.yaml` and feed decoded QR strings straight into `_QrCheckInSheet` (`student_attendance_screen.dart`).
- **Live QR Host Display**: add `qr_flutter` (`QrImageView(data: _qr.payloadString)`) inside `_LiveQrSheet` (`teacher_attendance_tab.dart`).
- **SignalR Live Updates**: add `signalr_netcore` connecting to `AppConfig.signalRHubUrl` (`/hubs/classdesk`) with Bearer access token for `QrAttendanceMarked` and `ExamViolation` live feeds.

---

## 6. Database Switch (When Ready)

1. Pick your free/managed PostgreSQL host (**Neon**, **Supabase**, or **Aiven**).
2. Add `Npgsql.EntityFrameworkCore.PostgreSQL` to `ClassDesk.Infrastructure` and update `Database:Provider = "PostgreSql"` + connection string in `.env` / user-secrets.
3. Generate EF Core `InitialCreate` migration and run against the cloud DB.
4. Patch the transitive `Microsoft.Bcl.Cryptography` `10.0.2` warning (`NU1903`) before production deployment.

---

## 7. Production Builds

```powershell
# Android Play Store Bundle (with production API URL!)
flutter build appbundle --release --dart-define=API_BASE_URL=https://api.yourdomain.com/api/v1

# Android APK for direct testing
flutter build apk --release --dart-define=API_BASE_URL=https://api.yourdomain.com/api/v1

# iOS (macOS / Xcode required)
flutter build ipa --release --dart-define=API_BASE_URL=https://api.yourdomain.com/api/v1
```
