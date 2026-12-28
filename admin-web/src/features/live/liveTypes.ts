/**
 * Live video: parent–teacher meetings and online classes (server: /meetings and /online-classes).
 * The call itself runs on the video service (LiveKit); ClassDesk decides who may join and hands out join passes.
 */
import type { BadgeTone } from '../../components/ui';
import { localeTag, tr } from '../../lib/i18n';

export type LiveKind = 'ParentMeeting' | 'OnlineClass';
export type LiveStatus = 'Scheduled' | 'Live' | 'Ended' | 'Cancelled';
export type AttendanceMark = 'Present' | 'Absent' | 'Late' | 'Leave';

export interface LiveSession {
  id: string;
  kind: LiveKind;
  status: LiveStatus;
  /** What the host typed; empty when left blank (see sessionTitle). */
  title: string;
  agenda: string | null;
  scheduledStartUtc: string;
  scheduledEndUtc: string;
  durationMinutes: number;
  startedAtUtc: string | null;
  endedAtUtc: string | null;
  hostName: string;
  teacherName: string | null;
  studentId: string | null;
  studentName: string | null;
  sectionId: string | null;
  classRoomName: string | null;
  sectionName: string | null;
  subjectId: string | null;
  subjectName: string | null;
  timetableSlotId: string | null;
  autoAttendance: boolean;
  attendanceFilled: boolean;
  cancelReason: string | null;
  /** Booked, but the time passed without it starting. */
  isMissed: boolean;
  canStart: boolean;
  canJoin: boolean;
  /** The person runs it (host, its teacher or an admin). */
  canManage: boolean;
  joinedCount: number;
}

export interface LiveJoin {
  sessionId: string;
  kind: LiveKind;
  title: string;
  serverUrl: string;
  token: string;
  identity: string;
  displayName: string;
  canModerate: boolean;
  scheduledEndUtc: string;
}

export interface LiveAttendee {
  userId: string | null;
  studentId: string | null;
  name: string;
  roleCode: string;
  rollNumber: string | null;
  joined: boolean;
  firstJoinedAtUtc: string | null;
  lastLeftAtUtc: string | null;
  minutesAttended: number;
  isOnline: boolean;
  removed: boolean;
  attendance: AttendanceMark | null;
}

export interface LiveReport {
  session: LiveSession;
  /** The video service reported joins and leaves, so times and minutes are exact. */
  timesAreExact: boolean;
  attendees: LiveAttendee[];
}

export interface MeetingStudent {
  studentId: string;
  fullName: string;
  admissionNumber: string;
  classRoomName: string;
  sectionName: string;
  rollNumber: string;
  parentCount: number;
}

export interface LiveClassTarget {
  sectionId: string;
  classRoomName: string;
  sectionName: string;
  subjectId: string;
  subjectName: string;
  studentCount: number;
}

export interface LivePeriod {
  timetableSlotId: string;
  sectionId: string;
  classRoomName: string;
  sectionName: string;
  subjectId: string;
  subjectName: string;
  periodNumber: number;
  startTime: string;
  endTime: string;
  isCancelled: boolean;
  liveSessionId: string | null;
  liveSessionStatus: LiveStatus | null;
}

export interface LiveClassOptions {
  targets: LiveClassTarget[];
  todayPeriods: LivePeriod[];
  attendanceOn: boolean;
}

/** Participant metadata set by the server in the join pass. */
export interface LiveParticipantInfo {
  role?: 'HOST' | 'TEACHER' | 'ADMIN' | 'STUDENT' | 'PARENT';
  moderator?: boolean;
}

/** The server address for each kind. */
export const apiBase = (kind: LiveKind) => (kind === 'ParentMeeting' ? '/meetings' : '/online-classes');

/** The call screen. */
export const roomPath = (kind: LiveKind, id: string) => `/live${apiBase(kind)}/${id}`;

/** Read the role the server put in a participant's metadata. */
export function participantInfo(metadata: string | undefined): LiveParticipantInfo {
  if (!metadata) return {};
  try {
    return JSON.parse(metadata) as LiveParticipantInfo;
  } catch {
    return {};
  }
}

/* ---- Labels (call at render time) ---------------------------------------------------------- */

/** The page and menu name. */
export function kindName(kind: LiveKind): string {
  return kind === 'ParentMeeting' ? tr('Parent–teacher meetings') : tr('Online classes');
}

/** What the host typed, or e.g. "Mathematics online class" / "Meeting about Aarav Desai". */
export function sessionTitle(s: Pick<LiveSession, 'kind' | 'title' | 'subjectName' | 'studentName'>): string {
  if (s.title.trim()) return s.title;
  if (s.kind === 'OnlineClass') return s.subjectName ? tr('{subject} online class', { subject: s.subjectName }) : tr('Online class');
  return s.studentName ? tr('Meeting about {student}', { student: s.studentName }) : tr('Parent–teacher meeting');
}

export function statusBadge(s: LiveSession): { label: string; tone: BadgeTone; live: boolean } {
  if (s.status === 'Live') return { label: tr('Live now'), tone: 'danger', live: true };
  if (s.status === 'Cancelled') return { label: tr('Cancelled'), tone: 'neutral', live: false };
  if (s.status === 'Ended') return { label: tr('Ended'), tone: 'neutral', live: false };
  if (s.isMissed) return { label: tr('Not held'), tone: 'warning', live: false };
  return { label: tr('Booked'), tone: 'info', live: false };
}

/** "TEACHER" → "Teacher" etc. for the people in a call. */
export function roleLabel(role: string | undefined, teacherWord: string): string {
  switch (role) {
    case 'HOST': return tr('Host');
    case 'TEACHER': return teacherWord;
    case 'ADMIN': return tr('Admin');
    case 'STUDENT': return tr('Student');
    case 'PARENT': return tr('Parent');
    default: return '';
  }
}

export function attendanceLabel(mark: AttendanceMark): string {
  switch (mark) {
    case 'Present': return tr('Present');
    case 'Absent': return tr('Absent');
    case 'Late': return tr('Late');
    case 'Leave': return tr('Leave');
  }
}

export const ATTENDANCE_TONE: Record<AttendanceMark, BadgeTone> = {
  Present: 'success',
  Late: 'warning',
  Absent: 'danger',
  Leave: 'info',
};

/** "5:30 pm" */
export function fmtClock(iso: string | Date): string {
  return new Date(iso).toLocaleTimeString(localeTag(), { hour: 'numeric', minute: '2-digit' });
}

/** "09:20:00" (timetable time) → "9:20 am" */
export function fmtTimeOfDay(hhmmss: string): string {
  const [h, m] = hhmmss.split(':').map(Number);
  return fmtClock(new Date(2000, 0, 1, h || 0, m || 0));
}

/** "Today · 5:30 – 6:00 pm", "Tomorrow · …", "Sat, 3 Jan · …" */
export function fmtWhen(startIso: string, endIso: string): string {
  const start = new Date(startIso);
  const today = new Date();
  const dayDiff = Math.round(
    (new Date(start.getFullYear(), start.getMonth(), start.getDate()).getTime() -
      new Date(today.getFullYear(), today.getMonth(), today.getDate()).getTime()) / 86_400_000,
  );
  const day = dayDiff === 0
    ? tr('Today')
    : dayDiff === 1
      ? tr('Tomorrow')
      : start.toLocaleDateString(localeTag(), { weekday: 'short', day: 'numeric', month: 'short' });
  return `${day} · ${fmtClock(start)} – ${fmtClock(endIso)}`;
}

/** "45 min" */
export function fmtMinutes(n: number): string {
  return tr('{n} min', { n });
}
