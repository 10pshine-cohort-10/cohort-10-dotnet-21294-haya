import { z } from 'zod';
import { TASK_PRIORITIES, TASK_STATUSES } from '../api/types';

// Client-side rules mirror the API's FluentValidation rules so users get instant feedback.
// The API still validates everything; these checks are only for convenience.

export const LIMITS = {
  fullName: 100,
  email: 256,
  userNameMin: 3,
  userNameMax: 50,
  passwordMin: 12,
  passwordMax: 128,
  passwordDistinct: 4,
  taskTitle: 200,
  taskDescription: 2000,
  categoryName: 50,
  search: 100,
} as const;

// eslint-disable-next-line no-control-regex
const CONTROL_CHARS = /[\u0000-\u001f\u007f]/;
// eslint-disable-next-line no-control-regex
const CONTROL_CHARS_EXCEPT_NEWLINES = /[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/;

const noControlChars = (value: string) => !CONTROL_CHARS.test(value);

const requiredText = (label: string, max: number) =>
  z
    .string()
    .trim()
    .min(1, `${label} is required.`)
    .max(max, `${label} must be at most ${max} characters.`)
    .refine(noControlChars, `${label} contains invalid characters.`);

export const passwordSchema = z
  .string()
  .min(LIMITS.passwordMin, `Use at least ${LIMITS.passwordMin} characters.`)
  .max(LIMITS.passwordMax, `Use at most ${LIMITS.passwordMax} characters.`)
  .refine((v) => v.trim().length > 0, 'Password cannot be only spaces.')
  .refine(
    (v) => new Set(v).size >= LIMITS.passwordDistinct,
    `Use at least ${LIMITS.passwordDistinct} different characters.`,
  );

function containsPersonalInfo(password: string, userName: string, email: string): boolean {
  const parts = [userName, email.split('@')[0] ?? ''].map((p) => p.trim().toLowerCase());
  const lower = password.toLowerCase();
  return parts.some((part) => part.length >= 3 && lower.includes(part));
}

export const loginSchema = z.object({
  userNameOrEmail: z
    .string()
    .trim()
    .min(1, 'Enter your user name or e-mail.')
    .max(LIMITS.email, 'That is too long.'),
  password: z.string().min(1, 'Enter your password.').max(LIMITS.passwordMax, 'That is too long.'),
});
export type LoginForm = z.infer<typeof loginSchema>;

export const registerSchema = z
  .object({
    fullName: requiredText('Full name', LIMITS.fullName),
    email: z
      .string()
      .trim()
      .min(1, 'E-mail is required.')
      .max(LIMITS.email, `E-mail must be at most ${LIMITS.email} characters.`)
      .pipe(z.email('Enter a valid e-mail address.')),
    userName: z
      .string()
      .trim()
      .min(LIMITS.userNameMin, `User name must be at least ${LIMITS.userNameMin} characters.`)
      .max(LIMITS.userNameMax, `User name must be at most ${LIMITS.userNameMax} characters.`)
      .regex(/^[A-Za-z0-9._-]+$/, "Only letters, digits, '.', '_' and '-'."),
    password: passwordSchema,
    confirmPassword: z.string(),
  })
  .refine((v) => !containsPersonalInfo(v.password, v.userName, v.email), {
    path: ['password'],
    message: 'Password must not contain your user name or e-mail.',
  })
  .refine((v) => v.password === v.confirmPassword, {
    path: ['confirmPassword'],
    message: 'Passwords do not match.',
  });
export type RegisterForm = z.infer<typeof registerSchema>;

export const changePasswordSchema = z
  .object({
    currentPassword: z.string().min(1, 'Enter your current password.').max(LIMITS.passwordMax),
    newPassword: passwordSchema,
    confirmPassword: z.string(),
  })
  .refine((v) => v.newPassword !== v.currentPassword, {
    path: ['newPassword'],
    message: 'New password must be different from the current one.',
  })
  .refine((v) => v.newPassword === v.confirmPassword, {
    path: ['confirmPassword'],
    message: 'Passwords do not match.',
  });
export type ChangePasswordForm = z.infer<typeof changePasswordSchema>;

export const taskSchema = z.object({
  title: requiredText('Title', LIMITS.taskTitle),
  description: z
    .string()
    .max(LIMITS.taskDescription, `Description must be at most ${LIMITS.taskDescription} characters.`)
    .refine((v) => !CONTROL_CHARS_EXCEPT_NEWLINES.test(v), 'Description contains invalid characters.'),
  status: z.enum(TASK_STATUSES),
  priority: z.enum(TASK_PRIORITIES),
  categoryId: z.string(),
  dueDate: z
    .string()
    .refine(
      (v) => v === '' || (v >= '2000-01-01' && v <= '2100-12-31'),
      'Pick a date between 2000 and 2100.',
    ),
  assignedToId: z.string(),
});
export type TaskForm = z.infer<typeof taskSchema>;

export const categorySchema = z.object({
  name: requiredText('Name', LIMITS.categoryName),
});
export type CategoryForm = z.infer<typeof categorySchema>;
