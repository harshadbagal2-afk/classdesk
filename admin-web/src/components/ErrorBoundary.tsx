import { Component, type ErrorInfo, type ReactNode } from 'react';
import { AlertTriangle, House, RefreshCw } from 'lucide-react';
import { tr } from '../lib/i18n';
import { BrandMark } from './Brand';
import { Button, EmptyState } from './ui';

/** The page's code couldn't be downloaded: a new version went live, or the connection dropped. */
function isLoadFailure(error: unknown): boolean {
  const text = error instanceof Error ? `${error.name} ${error.message}` : String(error);
  return /dynamically imported module|Importing a module script failed|ChunkLoadError|Loading chunk .+ failed|Unable to preload CSS/i.test(text);
}

interface Props {
  children: ReactNode;
  /** When this changes (e.g. the page address), a caught error is cleared so the next page can render. */
  resetKey?: string;
  /** Where "Go to home page" leads. */
  homePath?: string;
  /** Cover the whole screen (used around the entire app) instead of just the page area. */
  fullScreen?: boolean;
}

interface State {
  failed: boolean;
  loadFailure: boolean;
}

/**
 * Keeps one broken page from blanking the whole app. Without it, any error while drawing a page
 * removes everything on screen. With it, the menu and top bar stay usable and the page area shows
 * a calm message with a way out (reload, or go to the home page).
 */
export class ErrorBoundary extends Component<Props, State> {
  state: State = { failed: false, loadFailure: false };

  static getDerivedStateFromError(error: unknown): State {
    return { failed: true, loadFailure: isLoadFailure(error) };
  }

  componentDidCatch(error: unknown, info: ErrorInfo) {
    // Still visible to developers in the browser console.
    console.error('A page failed to display:', error, info.componentStack);
  }

  componentDidUpdate(prev: Props) {
    if (this.state.failed && prev.resetKey !== this.props.resetKey) this.setState({ failed: false, loadFailure: false });
  }

  render() {
    if (!this.state.failed) return this.props.children;

    const { loadFailure } = this.state;
    const title = loadFailure ? tr('This page needs a reload') : tr('This page couldn’t load');
    const description = loadFailure
      ? tr('ClassDesk may have been updated, or the connection dropped for a moment. Reload to continue. Your saved work is safe.')
      : tr('Something went wrong while showing this page. Reloading usually fixes it. Your saved work is safe.');
    const actions = (
      <div className="flex flex-wrap items-center justify-center gap-2">
        <Button onClick={() => window.location.reload()}>
          <RefreshCw className="h-4 w-4" /> {tr('Reload page')}
        </Button>
        <Button variant="secondary" onClick={() => window.location.assign(this.props.homePath ?? '/')}>
          <House className="h-4 w-4" /> {tr('Go to home page')}
        </Button>
      </div>
    );
    const card = <EmptyState icon={<AlertTriangle className="h-5 w-5" />} title={title} description={description} action={actions} />;

    if (this.props.fullScreen) {
      return (
        <div role="alert" className="flex min-h-full items-center justify-center bg-canvas px-4 py-10">
          <div className="cd-rise w-full max-w-lg space-y-6">
            <div className="flex justify-center">
              <BrandMark size={40} />
            </div>
            {card}
          </div>
        </div>
      );
    }
    return (
      <div role="alert" className="cd-rise mx-auto max-w-2xl pt-6">
        {card}
      </div>
    );
  }
}
