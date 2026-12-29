import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { AcademicYearProvider, AuthProvider, I18nProvider, ThemeProvider, ToastProvider } from './app/providers';
import { App } from './App';
import { ErrorBoundary } from './components/ErrorBoundary';
import { installPointerSpotlight } from './lib/motion';
import './index.css';

// Cards marked .cd-spotlight get a soft glow that follows the pointer.
installPointerSpotlight();

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      // Keep fetched module data fresh for 3 minutes (mutations still invalidate immediately),
      // so switching back and forth between sidebar modules renders instantaneously.
      staleTime: 3 * 60_000,
      gcTime: 15 * 60_000,
      retry: 1,
      refetchOnWindowFocus: false,
    },
  },
});

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    {/* Last resort: if anything outside a page fails, show a calm full-screen message instead of a blank screen. */}
    <ErrorBoundary fullScreen>
      <QueryClientProvider client={queryClient}>
        <ThemeProvider>
          <I18nProvider>
            <ToastProvider>
              <AuthProvider>
                <AcademicYearProvider>
                  <App />
                </AcademicYearProvider>
              </AuthProvider>
            </ToastProvider>
          </I18nProvider>
        </ThemeProvider>
      </QueryClientProvider>
    </ErrorBoundary>
  </StrictMode>,
);
