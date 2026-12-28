# ClassDesk Mobile App (Flutter — Android & iOS)

One Flutter codebase powering **4 role-tailored experiences** backed by the `.NET 11` ClassDesk REST API:

| Role | Experience | Tabs |
|---|---|---|
| **Student** | Learning hub | Home · Timetable · Attendance (+QR) · Exams · More |
| **Teacher** | Strictly scoped to assigned classes & subjects | Home · Attendance (+60s QR host) · Homework · Exams · More |
| **Parent** | Persistent **Child Switcher** for 1 or more siblings | Home · Attendance & Leave · Academics · Fees · More |
| **Admin** | Pocket Executive Console (badge counts!) | Home · Approvals · Directory · Alerts · More |

*(Accountant accounts are intentionally Web-only and see a friendly redirect screen on mobile.)*

---

## Current Status: **M7 Complete — All Mobile Phases Done!**

- ✅ **M1**: Material 3 Light & Dark themes, Dio single-flight refresh rotation, `flutter_secure_storage`, `en`/`hi`/`mr` i18n, full Auth flow, Workspace Switcher, Role Router, and live 4-role Home tabs (`GET /api/v1/mobile/home`)
- ✅ **M2**: Complete Student experience — Today/Weekly Timetable, Attendance Calendar + subject bars + 60s QR Check-In, Homework file/text submission + attachment download, Results progress + QuestPDF Report Card open/share, Fees ledger + **Cashfree-ready `PaymentLauncher`** (`CashfreeSandboxLauncher`) + Receipt PDF open/share, Notices (mark read + attachments) & Academic Calendar, Study Material (PDF/video links), Leave Requests apply/track, and Exams list tab
- ✅ **M3**: Fullscreen **Online Exam Runner** — server-clock-synced countdown timer, crash-safe local offline answer queue + `/sync`, question palette, mark for review, authenticated question images, Android `FLAG_SECURE` / iOS capture violation `MethodChannel` bridge, `AppBackground` lifecycle monitoring, auto-submit on timeout or N violations, and instant score / manual evaluation summary
- ✅ **M4**: Complete **Teacher experience** (strictly scoped to assigned sections & subjects) — Attendance (`Daily`/`PeriodWise`, Mark All Present, 60s QR host + copy/refresh), Homework post + submissions roster + grading + attachment download, Exams attempts/violations/re-attempt/manual grading/analytics, Weekly Schedule & Substitutions, Marks Entry Keypad, Class Leave approval/rejection, Scoped Class Notice publisher, and Study Material uploader
- ✅ **M5**: Complete **Parent experience** (persistent **Child Switcher** across siblings) — Child Attendance & subject breakdown + Apply/Track Leave, Child Academics (Timetable, Homework status, Results & Report Card PDF open/share), Child Fees + Cashfree checkout + Receipt PDF open/share, and School/Class/Child-targeted Notices & Calendar
- ✅ **M6**: Complete **Admin Pocket Console** — Executive KPIs + live Approvals Badge, one-tap Approvals Queue (Maker-Checker Discounts, Refunds, Exams, Leaves), Global Search & Directory, Ops Alerts (Low Attendance, Fee Defaulters + Send Reminder to All, Today's Substitutions), Broadcast School Notice, Fee Report Snapshot + PDF/Excel share, and searchable Audit Log Feed
- ✅ **M7**: Shared **Notification Center** wired across all 4 role AppBars, FCM `PushNotificationBridge` + `PushDeepLink` parser, expanded `en`/`hi`/`mr` localization catalog, and full release checklist (`docs/mobile-release-checklist.md`)

### Native Exam Anti-Cheat Hook (After Running `flutter create .`)
`ExamSecurity` in `lib/core/security/exam_security.dart` degrades safely until you add these snippets:
- **Android (`MainActivity.kt`)**: handle `MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "school.classdesk/exam_security")` with `window.addFlags(WindowManager.LayoutParams.FLAG_SECURE)` / `window.clearFlags(...)`.
- **iOS (`AppDelegate.swift`)**: register `EventChannel` `"school.classdesk/exam_security_events"` emitting `"Screenshot"` on `UIApplication.userDidTakeScreenshotNotification` and `"ScreenRecording"` on `UIScreen.capturedDidChangeNotification`.

---

## Prerequisites & First-Time Setup (Windows)

> [!NOTE]
> The Flutter SDK is not installed yet in this workspace, so `flutter pub get`, `flutter analyze`, and `flutter run` have not been executed locally yet.

1. Install **Android Studio** (finish the setup wizard so Android SDK, emulator & `adb` are installed).
2. Install **Flutter SDK** to `C:\src\flutter` and add `C:\src\flutter\bin` to your Windows `PATH`.
3. Verify with `flutter doctor`.
4. Generate the `android/` and `ios/` platform folders without overwriting `lib/` or `pubspec.yaml`:

```powershell
cd "c:\harshad\harshad new project\class-management\mobile-app"
flutter create . --org school.classdesk --project-name classdesk_mobile --platforms android,ios
flutter pub get
flutter analyze
```

---

## Running Against the Local `.NET 11` Backend

Start the backend API first (`http://localhost:5000`):

```powershell
cd "c:\harshad\harshad new project\class-management\backend"
dotnet run --project src/ClassDesk.Api --urls http://localhost:5000
```

Then run Flutter:
- **Android Emulator** (automatically uses `http://10.0.2.2:5000/api/v1`):
  ```powershell
  flutter run
  ```
- **iOS Simulator**:
  ```powershell
  flutter run
  ```
- **Physical Phone on Same Wi-Fi** (replace with your PC's LAN IP):
  ```powershell
  flutter run --dart-define=API_BASE_URL=http://192.168.1.50:5000/api/v1
  ```

### Demo Accounts (Debug Quick-Fill Chips Built Into Login Screen)
Password for all seeded accounts: **`Password@123`**
- Student: `student1@classdesk.school`
- Teacher: `teacher1@classdesk.school`
- Parent (2 siblings across Grade 9 & 10): `parent1@classdesk.school`
- Admin: `admin@classdesk.school`
- Accountant *(Web-only test)*: `accountant@classdesk.school`

---

## Mobile Build Roadmap
- **M1 (Done)**: Core, theme, Dio refresh rotation, Auth, Role Router, Workspace & Child switchers, live 4-role Home tabs
- **M2**: Student Weekly Timetable, Attendance Calendar + 60s QR Scanner, Homework submit, Results + QuestPDF, Fees + Razorpay, Notices, Leaves
- **M3**: Online Exam Runner (server-controlled timer, offline Hive queue + `/sync`, palette, review flag, `FLAG_SECURE` + iOS screenshot detection)
- **M4**: Teacher Attendance + Live 60s QR Host (SignalR), Homework post/grade, Exams live violation monitor & manual grading, Marks keypad, Leave review
- **M5**: Parent full tabs (Attendance/Leave, Academics + Report Card PDF, Fees + Razorpay + Receipt share, Notices)
- **M6**: Admin Pocket Console (Approvals queue, Global Search, Low Attendance/Defaulters/Substitutions, Broadcast Notice)
- **M7**: Firebase Cloud Messaging push deep links, `hi`/`mr` translation completion, APK/AAB builds
