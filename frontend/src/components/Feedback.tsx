import type { ReactNode } from 'react';
import { errorMessage } from '../lib/errors';
import { IconAlert } from './Icons';

export function Spinner({ label = 'Loading' }: { label?: string }) {
  return (
    <span className="spinner" role="status">
      <span className="visually-hidden">{label}</span>
    </span>
  );
}

export function FullPageLoader() {
  return (
    <div className="full-page-loader">
      <Spinner label="Loading your workspace" />
    </div>
  );
}

export function ErrorState({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  return (
    <div className="state-box state-box--error" role="alert">
      <IconAlert width={28} height={28} />
      <p>{errorMessage(error)}</p>
      {onRetry && (
        <button type="button" className="btn btn--ghost" onClick={onRetry}>
          Try again
        </button>
      )}
    </div>
  );
}

export function EmptyState({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="state-box">
      <svg className="state-box__art" viewBox="0 0 120 80" aria-hidden="true">
        <rect x="18" y="10" width="84" height="60" rx="6" />
        <path d="M32 28h40M32 40h56M32 52h28" />
        <circle cx="94" cy="60" r="12" />
        <path d="m89 60 4 4 7-8" />
      </svg>
      <h3>{title}</h3>
      {children}
    </div>
  );
}

export function FormAlert({ message }: { message: string | null }) {
  if (!message) {
    return null;
  }
  return (
    <div className="form-alert" role="alert">
      <IconAlert width={18} height={18} />
      <span>{message}</span>
    </div>
  );
}

export function SkeletonRows({ rows = 5 }: { rows?: number }) {
  return (
    <div className="skeleton-list" aria-hidden="true">
      {Array.from({ length: rows }, (_, i) => (
        <div key={i} className="skeleton-row">
          <span className="skeleton skeleton--wide" />
          <span className="skeleton skeleton--short" />
        </div>
      ))}
    </div>
  );
}
