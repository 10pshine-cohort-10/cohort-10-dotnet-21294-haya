import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { ApiError } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { safeRedirectPath } from '../lib/redirect';
import { Field, PasswordInput } from '../components/Field';
import { FormAlert } from '../components/Feedback';
import { loginSchema, type LoginForm } from '../lib/validation';
import { errorMessage } from '../lib/errors';
import { AuthLayout } from './AuthLayout';

interface LoginLocationState {
  from?: unknown;
  notice?: unknown;
}

export function LoginPage() {
  const { login } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const state = (location.state ?? {}) as LoginLocationState;
  const notice = typeof state.notice === 'string' ? state.notice : null;
  const [formError, setFormError] = useState<string | null>(null);

  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<LoginForm>({
    resolver: zodResolver(loginSchema),
    defaultValues: { userNameOrEmail: '', password: '' },
  });

  async function onSubmit(values: LoginForm) {
    setFormError(null);
    try {
      await login(values.userNameOrEmail, values.password);
      navigate(safeRedirectPath(state.from), { replace: true });
    } catch (error) {
      // The API returns the same message for unknown users, wrong passwords and locked accounts.
      setFormError(
        error instanceof ApiError && error.status === 401
          ? 'Incorrect user name, e-mail or password. After 5 failed attempts the account is locked for 15 minutes.'
          : errorMessage(error),
      );
    }
  }

  return (
    <AuthLayout title="Welcome back" subtitle="Sign in to see what is on your docket today.">
      {notice && (
        <p className="form-notice" role="status">
          {notice}
        </p>
      )}
      <FormAlert message={formError} />
      <form className="form" onSubmit={handleSubmit(onSubmit)} noValidate>
        <Field label="User name or e-mail" error={errors.userNameOrEmail?.message}>
          {(a11y) => (
            <input
              {...a11y}
              {...register('userNameOrEmail')}
              className="input"
              autoComplete="username"
              autoCapitalize="none"
              spellCheck={false}
              maxLength={256}
            />
          )}
        </Field>
        <Field label="Password" error={errors.password?.message}>
          {(a11y) => (
            <PasswordInput
              {...a11y}
              registration={register('password')}
              autoComplete="current-password"
              maxLength={128}
            />
          )}
        </Field>
        <button type="submit" className="btn btn--primary btn--block" disabled={isSubmitting}>
          {isSubmitting ? 'Signing in…' : 'Sign in'}
        </button>
      </form>
      <p className="auth__switch">
        New here? <Link to="/register">Create an account</Link>
      </p>
    </AuthLayout>
  );
}
