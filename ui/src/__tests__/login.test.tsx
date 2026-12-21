import { QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';
import { lockoutRemaining } from 'Login/LoginPage';

interface Call {
  method: string;
  path: string;
  body?: Record<string, unknown>;
}

type Answer = (call: Call) => Response | undefined;

// a fake XG: /auth as given, the rest by the answer
function mockApi(loggedIn: boolean, answer: Answer) {
  const calls: Call[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init?: RequestInit) => {
      const call = {
        method: init?.method ?? 'GET',
        path: url.replace('/api/v1', ''),
        body: init?.body ? JSON.parse(String(init.body)) : undefined,
      };
      if (call.path === '/auth') return new Response(JSON.stringify({ loggedIn, loginRequired: !loggedIn }));
      if (call.method !== 'GET') calls.push(call);
      return answer(call) ?? new Response(JSON.stringify([]));
    })
  );
  return calls;
}

function renderAt(path: string) {
  const router = createMemoryRouter(ROUTES, { initialEntries: [path] });
  render(
    <QueryClientProvider client={createQueryClient()}>
      <RouterProvider router={router} />
    </QueryClientProvider>
  );
  return router;
}

const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status });

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('Login', () => {
  it('shows the fixed text of a lockout already over by the browser clock', async () => {
    // the server's clock ahead of the browser's: the lockout it sends ended a second ago here
    const lockoutUntil = Date.now() - 1000;
    mockApi(false, (call) =>
      call.path === '/login' ? json(401, { message: 'Too many failed sign in attempts. Please try again in 0:01.', lockoutUntil }) : undefined
    );
    renderAt('/');
    fireEvent.change(await screen.findByLabelText('Username'), { target: { value: 'xdccgetarr' } });
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'wrong' } });
    fireEvent.click(screen.getByText('Login'));

    expect((await screen.findByRole('alert')).textContent).toBe('Incorrect Username or Password');
    expect((screen.getByText('Login').closest('button') as HTMLButtonElement).disabled).toBe(false);
  });

  it('counts a lockout down every second, then lets Login be pressed again', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    vi.setSystemTime(new Date('2026-12-01T12:00:00Z'));
    const lockoutUntil = Date.now() + 65_500;
    const calls = mockApi(false, (call) =>
      call.path === '/login' ? json(401, { message: 'Too many failed sign in attempts.', lockoutUntil }) : undefined
    );
    renderAt('/');
    fireEvent.change(await screen.findByLabelText('Username'), { target: { value: 'xdccgetarr' } });
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'wrong' } });
    // Remember Me unchecked: a cookie of the browser's session
    const rememberMe = screen.getByLabelText('Remember Me') as HTMLInputElement;
    expect(rememberMe.checked).toBe(true);
    fireEvent.click(rememberMe);
    fireEvent.click(screen.getByText('Login'));

    // the seconds rounded up, as m:ss
    expect((await screen.findByRole('alert')).textContent).toBe('Too many failed sign in attempts. Please try again in 1:06.');
    const button = screen.getByText('Login').closest('button') as HTMLButtonElement;
    expect(button.disabled).toBe(true);
    await act(async () => vi.advanceTimersByTime(1000));
    expect(screen.getByRole('alert').textContent).toBe('Too many failed sign in attempts. Please try again in 1:05.');

    await act(async () => vi.advanceTimersByTime(65_000));
    expect(screen.queryByRole('alert')).toBeNull();
    expect(button.disabled).toBe(false);
    expect(calls).toEqual([{ method: 'POST', path: '/login', body: { username: 'xdccgetarr', password: 'wrong', rememberMe: false } }]);
  });

  it('formats what is left as Sonarr does', () => {
    expect(lockoutRemaining(300_000, 0)).toBe('5:00');
    expect(lockoutRemaining(61_001, 0)).toBe('1:02');
    expect(lockoutRemaining(9_000, 0)).toBe('0:09');
    expect(lockoutRemaining(1, 0)).toBe('0:01');
    expect(lockoutRemaining(0, 0)).toBeNull();
  });

  it('writes a token to the log, then resets with it, and signs in again', async () => {
    const calls = mockApi(false, (call) => {
      if (call.path === '/reset-password/request') return json(200, { tokenUnavailable: false });
      if (call.path === '/reset-password') {
        return call.body?.token === 'abcdefghjkmnpqrstuvw' ? new Response(null, { status: 204 }) : json(401, { message: 'Invalid or expired reset token', resetFailed: true });
      }
      return undefined;
    });
    const router = renderAt('/');
    fireEvent.click(await screen.findByText('Forgot your password?'));

    expect(await screen.findByText('RESET YOUR PASSWORD')).toBeTruthy();
    expect(screen.getByText(/will write a single-use reset token to its log file/).textContent).toBe(
      'XDCCGetarr will write a single-use reset token to its log file. Copy it from the Auth-ResetRequested line in the latest log.'
    );
    expect(screen.getByText('I already have a reset token')).toBeTruthy();
    expect(screen.getByText('Back to sign in')).toBeTruthy();
    fireEvent.click(screen.getByText('Write a reset token to the log'));

    const token = (await screen.findByLabelText('Reset token')) as HTMLInputElement;
    expect(router.state.location.search).toBe('?resetPassword=true&tokenSent=true');
    expect(screen.getByText(/Enter the token from the/).textContent).toBe(
      "Enter the token from the Auth-ResetRequested line in the log. It's valid for 15 minutes and can only be used once. If you set XG__AUTH__RESETTOKEN, enter its value instead."
    );
    fireEvent.change(token, { target: { value: 'wrong' } });
    fireEvent.change(screen.getByLabelText('Username'), { target: { value: 'someone' } });
    fireEvent.change(screen.getByLabelText('New password'), { target: { value: 'an own one' } });
    fireEvent.change(screen.getByLabelText('Confirm new password'), { target: { value: 'an own one' } });
    fireEvent.click(screen.getByText('Reset password'));
    expect((await screen.findByRole('alert')).textContent).toBe('Invalid or expired reset token');
    expect(router.state.location.search).toContain('resetFailed=true');

    fireEvent.change(screen.getByLabelText('Reset token'), { target: { value: 'abcdefghjkmnpqrstuvw' } });
    fireEvent.click(screen.getByText('Reset password'));
    expect(await screen.findByText('Your password has been reset, sign in with your new password.')).toBeTruthy();
    expect(router.state.location.search).toBe('?passwordReset=true');
    expect(screen.getByLabelText('Password')).toBeTruthy();
    expect(calls.map((c) => c.path)).toEqual(['/reset-password/request', '/reset-password', '/reset-password']);
    expect(calls[2].body).toEqual({ token: 'abcdefghjkmnpqrstuvw', username: 'someone', password: 'an own one', passwordConfirmation: 'an own one' });
  });

  it('says when no new token was written, and shows what XG refuses', async () => {
    mockApi(false, (call) => {
      if (call.path === '/reset-password/request') return json(200, { tokenUnavailable: true });
      if (call.path === '/reset-password') {
        return call.body?.password !== call.body?.passwordConfirmation
          ? json(400, { message: 'Username and password are required, and the passwords must match', resetInvalid: true })
          : json(400, { message: "username must not contain ':'", resetInvalid: true });
      }
      return undefined;
    });
    renderAt('/?resetPassword=true');
    fireEvent.click(await screen.findByText('Write a reset token to the log'));
    expect(
      await screen.findByText(
        "A new reset token wasn't written to the log. One may already be active, so check the log first. Restarting XDCCGetarr clears it and lets you request another."
      )
    ).toBeTruthy();

    fireEvent.change(screen.getByLabelText('New password'), { target: { value: 'one' } });
    fireEvent.change(screen.getByLabelText('Confirm new password'), { target: { value: 'two' } });
    fireEvent.click(screen.getByText('Reset password'));
    expect((await screen.findByRole('alert')).textContent).toBe('Username and password are required, and the passwords must match');

    fireEvent.change(screen.getByLabelText('Username'), { target: { value: 'some:one' } });
    fireEvent.change(screen.getByLabelText('Confirm new password'), { target: { value: 'one' } });
    fireEvent.click(screen.getByText('Reset password'));
    await waitFor(() => expect(screen.getByRole('alert').textContent).toBe("username must not contain ':'"));
  });

  it('opens the reset panels also where no login is needed', async () => {
    mockApi(true, () => undefined);
    renderAt('/login?resetPassword=true');
    expect(await screen.findByText('Write a reset token to the log')).toBeTruthy();
  });
});
