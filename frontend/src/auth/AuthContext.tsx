import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { onSessionChange, refreshSession } from '../api/client';
import { authApi } from '../api/endpoints';
import type { UserProfile } from '../api/types';

type AuthStatus = 'loading' | 'authenticated' | 'anonymous';

export interface AuthContextValue {
  status: AuthStatus;
  user: UserProfile | null;
  isAdmin: boolean;
  login: (userNameOrEmail: string, password: string) => Promise<UserProfile>;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [status, setStatus] = useState<AuthStatus>('loading');
  const [user, setUser] = useState<UserProfile | null>(null);

  useEffect(() => {
    // Every session change (login, silent refresh, logout, expired refresh) flows through here.
    const unsubscribe = onSessionChange((session) => {
      setUser(session?.user ?? null);
      setStatus(session ? 'authenticated' : 'anonymous');
    });

    // After a page reload the access token is gone (memory only); the HttpOnly cookie restores the session.
    let cancelled = false;
    refreshSession().then((session) => {
      if (!cancelled && !session) {
        setStatus((current) => (current === 'loading' ? 'anonymous' : current));
      }
    });

    return () => {
      cancelled = true;
      unsubscribe();
    };
  }, []);

  const login = useCallback(async (userNameOrEmail: string, password: string) => {
    const session = await authApi.login(userNameOrEmail, password);
    return session.user;
  }, []);

  const logout = useCallback(() => authApi.logout(), []);

  const value = useMemo<AuthContextValue>(
    () => ({ status, user, isAdmin: user?.role === 'Admin', login, logout }),
    [status, user, login, logout],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error('useAuth must be used inside <AuthProvider>.');
  }
  return context;
}
