/**
 * Sends a student's exam answers to the server as they work — the website version of the mobile app's
 * offline queue (`exam_offline_queue.dart`).
 *
 * - Every change marks the question "pending". The caller writes pending answers to localStorage
 *   (`onPersist`) so a refresh, a crash or a dropped connection never loses them.
 * - One pending answer goes to `POST /exams/attempts/{id}/answer`; several (e.g. after being offline, or
 *   restored after a refresh) go together to `POST /exams/attempts/{id}/sync`.
 * - A failed send is retried with a growing pause (2 s → 15 s), and straight away when the browser comes
 *   back online (`retryNow`).
 * - Each change has a version number, so an answer edited while it was being sent stays pending and is sent again.
 */
import { apiRequest } from '../../lib/api';
import { isAttemptClosedError } from './examHelpers';
import type { SaveAnswerPayload } from './examTypes';

export interface SaveQueueState {
  /** Answers changed on this device and not yet confirmed by the server. */
  pending: number;
  /** A request is on its way. */
  saving: boolean;
  /** The last send failed; another try is planned. */
  retrying: boolean;
}

interface SaveQueueOptions {
  attemptId: string;
  /** Current answer for a question, read at send time so the newest value always goes out. */
  payload: (examQuestionId: string) => SaveAnswerPayload;
  onChange: (state: SaveQueueState) => void;
  /** Write the pending answers to this device. */
  onPersist: () => void;
  /** The server no longer accepts answers (time over or already submitted). */
  onClosed: (error: unknown) => void;
}

export class ExamSaveQueue {
  private readonly opts: SaveQueueOptions;
  private dirty = new Map<string, number>();
  private version = 0;
  private inflight: Promise<boolean> | null = null;
  private flushTimer: number | undefined;
  private retryTimer: number | undefined;
  private retryDelay = 0;
  private saving = false;
  private retrying = false;
  private stopped = false;

  constructor(opts: SaveQueueOptions) {
    this.opts = opts;
  }

  /** Ids of the questions whose answers are not saved on the server yet. */
  pendingIds(): string[] {
    return [...this.dirty.keys()];
  }

  get pendingCount(): number {
    return this.dirty.size;
  }

  /** An answer changed. It is sent after `delayMs` (0 for a click, a short pause while typing). */
  change(examQuestionId: string, delayMs: number) {
    if (this.stopped) return;
    this.dirty.set(examQuestionId, ++this.version);
    this.opts.onPersist();
    this.emit();
    window.clearTimeout(this.flushTimer);
    this.flushTimer = window.setTimeout(() => void this.flush(), delayMs);
  }

  /** Answers restored from this device after a refresh: send them as soon as possible. */
  restore(examQuestionIds: string[]) {
    for (const id of examQuestionIds) this.dirty.set(id, ++this.version);
    this.emit();
    if (this.dirty.size) void this.flush();
  }

  /** Send everything pending now. Resolves true when nothing is left unsaved. */
  flush(): Promise<boolean> {
    if (this.stopped) return Promise.resolve(this.dirty.size === 0);
    window.clearTimeout(this.flushTimer);
    if (!this.inflight) {
      this.inflight = this.run().finally(() => {
        this.inflight = null;
      });
    }
    return this.inflight;
  }

  /** Back online / back on the page: try again without waiting for the planned retry. */
  retryNow() {
    if (this.dirty.size && !this.stopped) void this.flush();
  }

  /** Stop all timers (exam finished or page left). Pending answers stay in this device's copy. */
  stop() {
    this.stopped = true;
    window.clearTimeout(this.flushTimer);
    window.clearTimeout(this.retryTimer);
  }

  private async run(): Promise<boolean> {
    // Loop: answers edited while a request was on its way are sent in the next round.
    for (let round = 0; round < 10 && this.dirty.size > 0 && !this.stopped; round++) {
      const batch = [...this.dirty.entries()];
      this.saving = true;
      this.emit();
      try {
        const items = batch.map(([id]) => this.opts.payload(id));
        const base = `/exams/attempts/${this.opts.attemptId}`;
        if (items.length === 1) {
          await apiRequest(`${base}/answer`, { method: 'POST', body: JSON.stringify(items[0]) });
        } else {
          await apiRequest(`${base}/sync`, { method: 'POST', body: JSON.stringify({ answers: items }) });
        }
        for (const [id, v] of batch) if (this.dirty.get(id) === v) this.dirty.delete(id);
        this.retrying = false;
        this.retryDelay = 0;
        window.clearTimeout(this.retryTimer);
        this.opts.onPersist();
      } catch (e) {
        this.saving = false;
        if (this.stopped) return false;
        if (isAttemptClosedError(e)) {
          this.emit();
          this.opts.onClosed(e);
          return false;
        }
        // Offline, server busy or any other failure: keep the answers and try again later.
        this.retrying = true;
        this.emit();
        this.scheduleRetry();
        return false;
      }
    }
    this.saving = false;
    this.emit();
    return this.dirty.size === 0;
  }

  private scheduleRetry() {
    window.clearTimeout(this.retryTimer);
    this.retryDelay = Math.min(15_000, Math.max(2_000, this.retryDelay * 2));
    this.retryTimer = window.setTimeout(() => void this.flush(), this.retryDelay);
  }

  private emit() {
    if (this.stopped) return;
    this.opts.onChange({ pending: this.dirty.size, saving: this.saving, retrying: this.retrying });
  }
}
