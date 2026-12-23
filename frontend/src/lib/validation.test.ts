import { describe, expect, it } from 'vitest';
import { categorySchema, changePasswordSchema, registerSchema, taskSchema } from './validation';

const validRegistration = {
  fullName: 'Haya Test',
  email: 'haya@example.com',
  userName: 'haya.test',
  password: 'calm river stones 42',
  confirmPassword: 'calm river stones 42',
};

function messages(result: {
  success: boolean;
  error?: { issues: { path: PropertyKey[]; message: string }[] };
}) {
  return Object.fromEntries((result.error?.issues ?? []).map((i) => [String(i.path[0]), i.message]));
}

describe('registerSchema', () => {
  it('accepts a valid registration', () => {
    expect(registerSchema.safeParse(validRegistration).success).toBe(true);
  });

  it('mirrors the API password and user name rules', () => {
    expect(
      messages(
        registerSchema.safeParse({ ...validRegistration, password: 'short', confirmPassword: 'short' }),
      ),
    ).toHaveProperty('password');
    expect(
      messages(
        registerSchema.safeParse({
          ...validRegistration,
          password: 'aaaaaaaaaaaaa',
          confirmPassword: 'aaaaaaaaaaaaa',
        }),
      ),
    ).toHaveProperty('password', 'Use at least 4 different characters.');
    expect(
      messages(registerSchema.safeParse({ ...validRegistration, userName: 'bad name!' })),
    ).toHaveProperty('userName');
    expect(messages(registerSchema.safeParse({ ...validRegistration, email: 'nope' }))).toHaveProperty(
      'email',
    );
  });

  it('rejects passwords containing the user name and mismatched confirmation', () => {
    const containsName = {
      ...validRegistration,
      password: 'haya.test-2026!',
      confirmPassword: 'haya.test-2026!',
    };
    expect(messages(registerSchema.safeParse(containsName))).toHaveProperty(
      'password',
      'Password must not contain your user name or e-mail.',
    );
    expect(
      messages(registerSchema.safeParse({ ...validRegistration, confirmPassword: 'other' })),
    ).toHaveProperty('confirmPassword');
  });

  it('rejects control characters in the name', () => {
    expect(
      messages(registerSchema.safeParse({ ...validRegistration, fullName: 'Ha\u0000ya' })),
    ).toHaveProperty('fullName');
  });
});

describe('changePasswordSchema', () => {
  it('requires a different new password', () => {
    const same = {
      currentPassword: 'calm river stones 42',
      newPassword: 'calm river stones 42',
      confirmPassword: 'calm river stones 42',
    };
    expect(messages(changePasswordSchema.safeParse(same))).toHaveProperty('newPassword');
  });
});

describe('taskSchema', () => {
  const task = {
    title: 'A',
    description: '',
    status: 'Pending',
    priority: 'Low',
    categoryId: '',
    dueDate: '',
    assignedToId: '',
  };

  it('allows line breaks in the description but not other control characters', () => {
    expect(taskSchema.safeParse({ ...task, description: 'line 1\nline 2\r\n' }).success).toBe(true);
    expect(taskSchema.safeParse({ ...task, description: 'bell\u0007' }).success).toBe(false);
  });

  it('requires a title and limits the due date range', () => {
    expect(messages(taskSchema.safeParse({ ...task, title: '   ' }))).toHaveProperty('title');
    expect(messages(taskSchema.safeParse({ ...task, dueDate: '1999-12-31' }))).toHaveProperty('dueDate');
    expect(taskSchema.safeParse({ ...task, status: 'Done' }).success).toBe(false);
  });
});

describe('categorySchema', () => {
  it('limits the name to 50 characters', () => {
    expect(categorySchema.safeParse({ name: 'x'.repeat(50) }).success).toBe(true);
    expect(categorySchema.safeParse({ name: 'x'.repeat(51) }).success).toBe(false);
  });
});
