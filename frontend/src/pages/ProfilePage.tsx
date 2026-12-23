import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate } from 'react-router-dom';
import { ApiError } from '../api/client';
import { authApi, usersApi } from '../api/endpoints';
import { useAuth } from '../auth/AuthContext';
import { Avatar } from '../components/Badges';
import { Field, PasswordInput } from '../components/Field';
import { ErrorState, FormAlert, SkeletonRows } from '../components/Feedback';
import { IconLogout, IconShield } from '../components/Icons';
import { PageHeader } from '../components/Layout';
import { useToast } from '../components/Toast';
import { errorMessage } from '../lib/errors';
import { useAsync } from '../lib/useAsync';
import { LIMITS, changePasswordSchema, type ChangePasswordForm } from '../lib/validation';

export function ProfilePage() {
  const { logout } = useAuth();
  const navigate = useNavigate();
  const toast = useToast();
  const profile = useAsync((signal) => usersApi.me(signal), []);

  async function handleLogout() {
    try {
      await logout();
    } catch {
      // Local session is cleared anyway.
    }
    toast.success('You have been signed out.');
    navigate('/login', { replace: true });
  }

  return (
    <>
      <PageHeader
        eyebrow="Account"
        title="Your profile"
        actions={
          <button type="button" className="btn btn--ghost" onClick={handleLogout}>
            <IconLogout width={18} height={18} /> Sign out
          </button>
        }
      />

      <div className="profile">
        <section className="panel profile__card" aria-labelledby="details-heading">
          <h2 id="details-heading" className="visually-hidden">
            Details
          </h2>
          {profile.error ? (
            <ErrorState error={profile.error} onRetry={profile.reload} />
          ) : !profile.data ? (
            <SkeletonRows rows={4} />
          ) : (
            <>
              <div className="profile__identity">
                <Avatar name={profile.data.fullName} size="lg" />
                <div>
                  <p className="profile__name">{profile.data.fullName}</p>
                  <p className="muted">@{profile.data.userName}</p>
                </div>
                <span className={`role-pill role-pill--${profile.data.role.toLowerCase()}`}>
                  {profile.data.role === 'Admin' && <IconShield width={16} height={16} />}
                  {profile.data.role === 'Admin' ? 'Administrator' : 'Member'}
                </span>
              </div>
              <dl className="meta-list meta-list--profile">
                <div>
                  <dt>Full name</dt>
                  <dd>{profile.data.fullName}</dd>
                </div>
                <div>
                  <dt>E-mail</dt>
                  <dd>{profile.data.email}</dd>
                </div>
                <div>
                  <dt>User name</dt>
                  <dd>{profile.data.userName}</dd>
                </div>
                <div>
                  <dt>Role</dt>
                  <dd>{profile.data.role}</dd>
                </div>
              </dl>
            </>
          )}
        </section>

        <ChangePasswordPanel />
      </div>
    </>
  );
}

function ChangePasswordPanel() {
  const toast = useToast();
  const [formError, setFormError] = useState<string | null>(null);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<ChangePasswordForm>({
    resolver: zodResolver(changePasswordSchema),
    defaultValues: { currentPassword: '', newPassword: '', confirmPassword: '' },
  });

  async function onSubmit(values: ChangePasswordForm) {
    setFormError(null);
    try {
      await authApi.changePassword(values.currentPassword, values.newPassword);
      // The session has ended, so the route guard sends the user to the login page.
      // A toast survives that navigation; router state would be replaced by the guard.
      toast.success('Password changed. You were signed out everywhere; sign in with your new password.');
    } catch (error) {
      if (error instanceof ApiError && error.status === 400) {
        const current = error.fieldErrors.currentPassword?.[0];
        const next = error.fieldErrors.newPassword?.[0];
        if (current) {
          setError('currentPassword', { message: current });
        }
        if (next) {
          setError('newPassword', { message: next });
        }
        if (current || next) {
          return;
        }
      }
      setFormError(errorMessage(error));
    }
  }

  return (
    <section className="panel" aria-labelledby="password-heading">
      <h2 id="password-heading" className="panel__title">
        Change password
      </h2>
      <p className="muted panel__lead">
        For your safety this signs you out on every device. Use at least {LIMITS.passwordMin} characters.
      </p>
      <FormAlert message={formError} />
      <form className="form" onSubmit={handleSubmit(onSubmit)} noValidate>
        <Field label="Current password" error={errors.currentPassword?.message}>
          {(a11y) => (
            <PasswordInput
              {...a11y}
              registration={register('currentPassword')}
              autoComplete="current-password"
              maxLength={LIMITS.passwordMax}
            />
          )}
        </Field>
        <Field label="New password" error={errors.newPassword?.message}>
          {(a11y) => (
            <PasswordInput
              {...a11y}
              registration={register('newPassword')}
              autoComplete="new-password"
              maxLength={LIMITS.passwordMax}
            />
          )}
        </Field>
        <Field label="Confirm new password" error={errors.confirmPassword?.message}>
          {(a11y) => (
            <PasswordInput
              {...a11y}
              registration={register('confirmPassword')}
              autoComplete="new-password"
              maxLength={LIMITS.passwordMax}
            />
          )}
        </Field>
        <button type="submit" className="btn btn--primary" disabled={isSubmitting}>
          {isSubmitting ? 'Updating…' : 'Update password'}
        </button>
      </form>
    </section>
  );
}
