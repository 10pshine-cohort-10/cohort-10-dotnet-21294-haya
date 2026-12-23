import { Navigate, Outlet, useLocation } from 'react-router-dom';
import { FullPageLoader } from '../components/Feedback';
import { safeRedirectPath } from '../lib/redirect';
import { useAuth } from './AuthContext';

/** Pages behind this guard need a signed-in user; others are sent to the login page and brought back after. */
export function RequireAuth() {
  const { status } = useAuth();
  const location = useLocation();

  if (status === 'loading') {
    return <FullPageLoader />;
  }
  if (status === 'anonymous') {
    return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />;
  }
  return <Outlet />;
}

/**
 * Hides admin pages from regular users. This is only about navigation: the API checks the role
 * (from the database) on every admin request, so hiding a page is never the security boundary.
 */
export function RequireAdmin() {
  const { isAdmin } = useAuth();
  return isAdmin ? <Outlet /> : <Navigate to="/" replace />;
}

/** Login and register are pointless for a signed-in user. */
export function RedirectIfAuthenticated() {
  const { status } = useAuth();
  const location = useLocation();
  if (status === 'loading') {
    return <FullPageLoader />;
  }
  if (status === 'authenticated') {
    // Right after login this guard re-renders first, so it must honour the page the user originally asked for.
    const from = (location.state as { from?: unknown } | null)?.from;
    return <Navigate to={safeRedirectPath(from)} replace />;
  }
  return <Outlet />;
}
