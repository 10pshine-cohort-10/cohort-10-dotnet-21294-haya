import { describe, expect, it } from 'vitest';
import { dueState, fromDateInputValue, initials, relativeDue, toDateInputValue } from './format';

const now = new Date(2026, 11, 23, 15, 0, 0);
const day = (offset: number) => new Date(2026, 11, 23 + offset, 23, 59).toISOString();

describe('dueState', () => {
  it('classifies due dates relative to today', () => {
    expect(dueState(null, 'Pending', now)).toBe('none');
    expect(dueState(day(-1), 'Pending', now)).toBe('overdue');
    expect(dueState(day(0), 'InProgress', now)).toBe('today');
    expect(dueState(day(3), 'Pending', now)).toBe('soon');
    expect(dueState(day(10), 'Pending', now)).toBe('later');
  });

  it('never marks a completed task as overdue', () => {
    expect(dueState(day(-5), 'Completed', now)).toBe('done');
  });
});

describe('relativeDue', () => {
  it('uses friendly wording', () => {
    expect(relativeDue(day(0), 'Pending', now)).toBe('Due today');
    expect(relativeDue(day(1), 'Pending', now)).toBe('Due tomorrow');
    expect(relativeDue(day(-1), 'Pending', now)).toBe('Overdue by 1 day');
    expect(relativeDue(day(-4), 'Pending', now)).toBe('Overdue by 4 days');
    expect(relativeDue(day(5), 'Pending', now)).toBe('Due in 5 days');
    expect(relativeDue(null, 'Pending', now)).toBe('No due date');
  });
});

describe('date input conversion', () => {
  it('round-trips a calendar day through ISO', () => {
    const iso = fromDateInputValue('2026-12-31');
    expect(iso).not.toBeNull();
    expect(toDateInputValue(iso)).toBe('2026-12-31');
  });

  it('rejects malformed values', () => {
    expect(fromDateInputValue('31/12/2026')).toBeNull();
    expect(fromDateInputValue('')).toBeNull();
    expect(toDateInputValue('not a date')).toBe('');
    expect(toDateInputValue(null)).toBe('');
  });
});

describe('initials', () => {
  it('takes first and last name letters', () => {
    expect(initials('Ada Byron Lovelace')).toBe('AL');
    expect(initials('  cher ')).toBe('C');
    expect(initials('')).toBe('?');
  });
});
