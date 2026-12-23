import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm, type Path } from 'react-hook-form';
import { Link, useNavigate } from 'react-router-dom';
import { ApiError } from '../api/client';
import { authApi } from '../api/endpoints';
import { Field, PasswordInput } from '../components/Field';
import { FormAlert } from '../components/Feedback';
import { LIMITS, registerSchema, type RegisterForm } from '../lib/validation';
import { errorMessage } from '../lib/errors';
import { AuthLayout } from './AuthLayout';

const FIELDS = ['fullName', 'email', 'userName', 'password'] as const;

export function RegisterPage() {
  const navigate = useNavigate();
  const [formError, setFormError] = useState<string | null>(null);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<RegisterForm>({
    resolver: zodResolver(registerSchema),
    defaultValues: { fullName: '', email: '', userName: '', password: '', confirmPassword: '' },
  });

  async function onSubmit(values: RegisterForm) {
    setFormError(null);
    try {
      await authApi.register({
        fullName: values.fullName,
        email: values.email,
        userName: values.userName,
        password: values.password,
      });
      navigate('/login', {
        replace: true,
        state: { notice: 'Account created. Sign in with your new user name or e-mail.' },
      });
    } catch (error) {
      if (error instanceof ApiError && error.status === 400) {
        let mapped = false;
        for (const field of FIELDS) {
          const message = error.fieldErrors[field]?.[0];
          if (message) {
            setError(field as Path<RegisterForm>, { message });
            mapped = true;
          }
        }
        if (mapped) {
          return;
        }
      }
      setFormError(errorMessage(error));
    }
  }

  return (
    <AuthLayout
      title="Create your account"
      subtitle="It takes a minute. Admins can assign you tasks right after."
    >
      <FormAlert message={formError} />
      <form className="form" onSubmit={handleSubmit(onSubmit)} noValidate>
        <Field label="Full name" error={errors.fullName?.message}>
          {(a11y) => (
            <input
              {...a11y}
              {...register('fullName')}
              className="input"
              autoComplete="name"
              maxLength={LIMITS.fullName}
            />
          )}
        </Field>
        <div className="form__row">
          <Field label="E-mail" error={errors.email?.message}>
            {(a11y) => (
              <input
                {...a11y}
                {...register('email')}
                type="email"
                className="input"
                autoComplete="email"
                autoCapitalize="none"
                spellCheck={false}
                maxLength={LIMITS.email}
              />
            )}
          </Field>
          <Field label="User name" error={errors.userName?.message} hint="Letters, digits, . _ -">
            {(a11y) => (
              <input
                {...a11y}
                {...register('userName')}
                className="input"
                autoComplete="username"
                autoCapitalize="none"
                spellCheck={false}
                maxLength={LIMITS.userNameMax}
              />
            )}
          </Field>
        </div>
        <Field
          label="Password"
          error={errors.password?.message}
          hint={`At least ${LIMITS.passwordMin} characters. A short sentence works well.`}
        >
          {(a11y) => (
            <PasswordInput
              {...a11y}
              registration={register('password')}
              autoComplete="new-password"
              maxLength={LIMITS.passwordMax}
            />
          )}
        </Field>
        <Field label="Confirm password" error={errors.confirmPassword?.message}>
          {(a11y) => (
            <PasswordInput
              {...a11y}
              registration={register('confirmPassword')}
              autoComplete="new-password"
              maxLength={LIMITS.passwordMax}
            />
          )}
        </Field>
        <button type="submit" className="btn btn--primary btn--block" disabled={isSubmitting}>
          {isSubmitting ? 'Creating account…' : 'Create account'}
        </button>
      </form>
      <p className="auth__switch">
        Already have an account? <Link to="/login">Sign in</Link>
      </p>
    </AuthLayout>
  );
}
