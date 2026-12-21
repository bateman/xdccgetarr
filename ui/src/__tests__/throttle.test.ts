import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import throttle from 'Utilities/throttle';

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

describe('throttle', () => {
  it('calls at once, then once a period and once after the last call', () => {
    const fn = vi.fn();
    const throttled = throttle(fn, 10);

    throttled();
    expect(fn).toHaveBeenCalledTimes(1);

    throttled();
    throttled();
    expect(fn).toHaveBeenCalledTimes(1);

    vi.advanceTimersByTime(10);
    expect(fn).toHaveBeenCalledTimes(2);

    vi.advanceTimersByTime(100);
    expect(fn).toHaveBeenCalledTimes(2);

    throttled();
    expect(fn).toHaveBeenCalledTimes(3);
  });

  it('calls once a period while calls keep coming', () => {
    const fn = vi.fn();
    const throttled = throttle(fn, 10);

    for (let i = 0; i < 50; i++) {
      throttled();
      vi.advanceTimersByTime(1);
    }
    vi.advanceTimersByTime(10);

    // at 0, 10, 20, 30 and 40 ms, and once after the last call
    expect(fn).toHaveBeenCalledTimes(6);
  });
});
