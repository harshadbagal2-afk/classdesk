/**
 * Errors raised while a dialog is open are shown inside that dialog — where the person is looking —
 * instead of as a toast in the corner, which is easy to miss (or hidden behind other windows).
 *
 * Every open dialog listens; the most recently opened one (the one on top) gets the error.
 * `push('error', …)` from useToast() routes here automatically, so forms need no extra code.
 */
export interface ShownError {
  id: number;
  /** Short heading such as "Please check", or null when the text is a plain sentence. */
  title: string | null;
  /** The exact reasons, already in the user's language. */
  lines: string[];
}

type Listener = (error: ShownError) => void;
const listeners: Listener[] = [];

/** Called by an open dialog. Returns the function that stops listening. */
export function listenForDialogErrors(listener: Listener): () => void {
  listeners.push(listener);
  return () => {
    const i = listeners.lastIndexOf(listener);
    if (i >= 0) listeners.splice(i, 1);
  };
}

/** Hands the error to the dialog on top. Returns false when no dialog is open. */
export function showInOpenDialog(error: ShownError): boolean {
  const top = listeners[listeners.length - 1];
  if (!top) return false;
  top(error);
  return true;
}
