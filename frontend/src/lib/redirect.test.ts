import { describe, expect, it } from 'vitest';
import { safeRedirectPath } from './redirect';

describe('safeRedirectPath', () => {
  it.each(['/tasks', '/tasks/abc?status=Pending'])('keeps in-app path %s', (path) => {
    expect(safeRedirectPath(path)).toBe(path);
  });

  it.each([
    '//evil.example',
    'https://evil.example',
    '/\\evil.example',
    'javascript:alert(1)',
    42,
    undefined,
  ])('replaces unsafe target %s with /', (value) => {
    expect(safeRedirectPath(value)).toBe('/');
  });
});
