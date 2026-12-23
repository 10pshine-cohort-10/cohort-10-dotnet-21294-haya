import { useEffect, useState, type ReactNode } from 'react';
import { Link, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import { Avatar } from './Badges';
import {
  IconHome,
  IconList,
  IconLogout,
  IconMenu,
  IconClose,
  IconPlus,
  IconTag,
  IconUser,
  IconUsers,
} from './Icons';
import { useToast } from './Toast';

export function Brand() {
  return (
    <span className="brand">
      <svg className="brand__mark" viewBox="0 0 32 32" aria-hidden="true">
        <rect width="32" height="32" rx="7" />
        <path d="M9 8h8.5a7.5 7.5 0 0 1 0 15H9z" />
        <circle cx="23.5" cy="23.5" r="3.5" />
      </svg>
      <span className="brand__name">Docket</span>
    </span>
  );
}

export function Layout() {
  const { user, isAdmin, logout } = useAuth();
  const navigate = useNavigate();
  const toast = useToast();
  const location = useLocation();
  const [menuOpen, setMenuOpen] = useState(false);

  // Close the mobile menu after navigating.
  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- reacting to a route change
    setMenuOpen(false);
  }, [location.pathname]);

  async function handleLogout() {
    try {
      await logout();
    } catch {
      // The local session is cleared anyway (see authApi.logout).
    }
    toast.success('You have been signed out.');
    navigate('/login', { replace: true });
  }

  return (
    <div className="shell">
      <a className="skip-link" href="#main">
        Skip to content
      </a>

      <header className="topbar">
        <Link to="/" className="topbar__brand">
          <Brand />
        </Link>
        <button
          type="button"
          className="btn btn--icon"
          aria-label={menuOpen ? 'Close menu' : 'Open menu'}
          aria-expanded={menuOpen}
          aria-controls="sidebar"
          onClick={() => setMenuOpen((open) => !open)}
        >
          {menuOpen ? <IconClose /> : <IconMenu />}
        </button>
      </header>

      <aside id="sidebar" className={`sidebar${menuOpen ? ' is-open' : ''}`}>
        <Link to="/" className="sidebar__brand">
          <Brand />
        </Link>

        <Link to="/tasks/new" className="btn btn--primary sidebar__cta">
          <IconPlus width={18} height={18} /> New task
        </Link>

        <nav aria-label="Main">
          <p className="sidebar__heading">Workspace</p>
          <ul className="nav-list">
            <li>
              <NavLink to="/" end className="nav-link">
                <IconHome /> Dashboard
              </NavLink>
            </li>
            <li>
              <NavLink to="/tasks" className="nav-link">
                <IconList /> Tasks
              </NavLink>
            </li>
            <li>
              <NavLink to="/profile" className="nav-link">
                <IconUser /> Profile
              </NavLink>
            </li>
          </ul>

          {isAdmin && (
            <>
              <p className="sidebar__heading">Admin</p>
              <ul className="nav-list">
                <li>
                  <NavLink to="/admin/users" className="nav-link">
                    <IconUsers /> Users
                  </NavLink>
                </li>
                <li>
                  <NavLink to="/admin/categories" className="nav-link">
                    <IconTag /> Categories
                  </NavLink>
                </li>
              </ul>
            </>
          )}
        </nav>

        {user && (
          <div className="sidebar__user">
            <Avatar name={user.fullName} />
            <div className="sidebar__user-text">
              <span className="sidebar__user-name">{user.fullName}</span>
              <span className="sidebar__user-role">{user.role === 'Admin' ? 'Administrator' : 'Member'}</span>
            </div>
            <button
              type="button"
              className="btn btn--icon"
              onClick={handleLogout}
              aria-label="Sign out"
              title="Sign out"
            >
              <IconLogout />
            </button>
          </div>
        )}
      </aside>

      {menuOpen && <div className="scrim" aria-hidden="true" onClick={() => setMenuOpen(false)} />}

      <main id="main" className="main" tabIndex={-1}>
        <Outlet />
      </main>
    </div>
  );
}

export function PageHeader({
  eyebrow,
  title,
  actions,
  children,
}: {
  eyebrow?: string;
  title: string;
  actions?: ReactNode;
  children?: ReactNode;
}) {
  useEffect(() => {
    document.title = `${title} · Docket`;
  }, [title]);

  return (
    <header className="page-header">
      <div>
        {eyebrow && <p className="eyebrow">{eyebrow}</p>}
        <h1 className="page-title">{title}</h1>
        {children}
      </div>
      {actions && <div className="page-header__actions">{actions}</div>}
    </header>
  );
}
