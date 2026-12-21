// Sonarr's login page (frontend/src/login.html, GPL-3.0-or-later) as a React page,
// modified for XDCCGetarr on 2026-12-20: no SSO, and the name instead of the logo.
// modified for XDCCGetarr on 2026-12-20: XDCCGetarr's logo above the name.
// modified for XDCCGetarr on 2026-12-20: the instance name.
// modified for XDCCGetarr on 2026-12-21: Sonarr's username field again.
// modified for XDCCGetarr on 2026-12-21: Sonarr's Remember Me, lockout countdown and password
// reset panels, on the same URL flags, through XG's JSON API instead of form posts.
import classNames from 'classnames';
import React, { FormEvent, useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { ApiError } from 'Api/client';
import { useLogin, useRequestPasswordReset, useResetPassword } from 'Api/hooks';
import Logo from 'Components/Page/Logo';
import { INSTANCE_NAME } from 'Utilities/instance';
import styles from './LoginPage.module.css';

// Sonarr's text of XG's ResetInvalid
const RESET_INVALID = 'Username and password are required, and the passwords must match';

// what is left of a lockout as Sonarr shows it, m:ss with the seconds rounded up; null once it is over
export function lockoutRemaining(lockoutUntil: number, now: number) {
  const remainingSeconds = Math.ceil((lockoutUntil - now) / 1000);

  if (remainingSeconds <= 0) {
    return null;
  }

  const minutes = Math.floor(remainingSeconds / 60);
  const seconds = remainingSeconds % 60;

  return `${minutes}:${seconds < 10 ? '0' : ''}${seconds}`;
}

function SignInPanel({ isPasswordReset }: { isPasswordReset: boolean }) {
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [rememberMe, setRememberMe] = useState(true);
  const [remaining, setRemaining] = useState<string | null>(null);
  // a lockout already over by the browser's clock when it came: Sonarr's fixed text, Login enabled
  const [isPastLockout, setIsPastLockout] = useState(false);
  const login = useLogin();
  const { reset } = login;

  const error = login.error as ApiError | null;
  const lockoutUntil = typeof error?.body?.lockoutUntil === 'number' ? error.body.lockoutUntil : null;

  // updated every second; at 0 the message goes and Login works again, as Sonarr's
  useEffect(() => {
    setIsPastLockout(false);

    if (lockoutUntil === null) {
      setRemaining(null);

      return undefined;
    }

    if (lockoutRemaining(lockoutUntil, Date.now()) === null) {
      setRemaining(null);
      setIsPastLockout(true);

      return undefined;
    }

    let timer: ReturnType<typeof setInterval> | undefined;

    const update = () => {
      const left = lockoutRemaining(lockoutUntil, Date.now());

      setRemaining(left);

      if (left === null) {
        clearInterval(timer);
        reset();
      }
    };

    timer = setInterval(update, 1000);
    update();

    return () => clearInterval(timer);
  }, [lockoutUntil, reset]);

  const isLockedOut = remaining !== null;

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault();

    if (username && password && !login.isPending && !isLockedOut) {
      login.mutate({ username, password, rememberMe });
    }
  };

  return (
    <div className={styles.panelBody}>
      <div className={styles.signIn}>SIGN IN TO CONTINUE</div>

      <form onSubmit={handleSubmit}>
        <div className={styles.formGroup}>
          <input
            id="username"
            className={styles.formInput}
            type="text"
            name="username"
            placeholder="Username"
            aria-label="Username"
            autoComplete="username"
            autoCapitalize="off"
            autoFocus={true}
            value={username}
            onChange={(event) => setUsername(event.target.value)}
          />
        </div>

        <div className={styles.formGroup}>
          <input
            id="password"
            className={styles.formInput}
            type="password"
            name="password"
            placeholder="Password"
            aria-label="Password"
            autoComplete="current-password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
          />
        </div>

        <div className={styles.rememberMeContainer}>
          <span className={styles.rememberMe}>
            <input
              type="checkbox"
              name="rememberMe"
              id="rememberMe"
              checked={rememberMe}
              onChange={(event) => setRememberMe(event.target.checked)}
            />{' '}
            <label htmlFor="rememberMe">Remember Me</label>
          </span>

          <Link to={{ search: '?resetPassword=true' }} className={styles.forgotPassword}>
            Forgot your password?
          </Link>
        </div>

        <button className={styles.button} type="submit" disabled={login.isPending || isLockedOut}>
          Login
        </button>

        {error && (lockoutUntil === null || isLockedOut || isPastLockout) ? (
          <div className={styles.loginFailed} role="alert">
            {isLockedOut
              ? `Too many failed sign in attempts. Please try again in ${remaining}.`
              : error.status === 401
                ? 'Incorrect Username or Password'
                : error.message}
          </div>
        ) : null}

        {isPasswordReset ? (
          <div className={styles.resetSucceeded}>Your password has been reset, sign in with your new password.</div>
        ) : null}
      </form>
    </div>
  );
}

function ResetRequestPanel() {
  const [, setSearchParams] = useSearchParams();
  const request = useRequestPasswordReset();

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault();

    if (!request.isPending) {
      request.mutate(undefined, {
        onSuccess: (answer) =>
          setSearchParams(
            answer.tokenUnavailable
              ? { resetPassword: 'true', tokenSent: 'true', tokenUnavailable: 'true' }
              : { resetPassword: 'true', tokenSent: 'true' }
          ),
      });
    }
  };

  return (
    <div className={styles.panelBody}>
      <div className={styles.signIn}>RESET YOUR PASSWORD</div>

      <form onSubmit={handleSubmit}>
        <div className={styles.resetNote}>
          {INSTANCE_NAME} will write a single-use reset token to its log file. Copy it from the{' '}
          <code>Auth-ResetRequested</code> line in the latest log.
        </div>

        <button type="submit" className={`${styles.button} ${styles.buttonWrap}`} disabled={request.isPending}>
          Write a reset token to the log
        </button>

        {request.error ? (
          <div className={styles.loginFailed} role="alert">
            {request.error.message}
          </div>
        ) : null}
      </form>

      <Link to={{ search: '?resetPassword=true&tokenSent=true' }} className={classNames(styles.button, styles.buttonDefault)}>
        I already have a reset token
      </Link>

      <Link to={{ search: '' }} className={styles.backToLogin}>
        Back to sign in
      </Link>
    </div>
  );
}

function ResetPanel() {
  const [searchParams, setSearchParams] = useSearchParams();
  const [token, setToken] = useState('');
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [passwordConfirmation, setPasswordConfirmation] = useState('');
  // what XG refuses beyond Sonarr's checks (a ':' in the username, the default password), as it says it
  const [refused, setRefused] = useState<string | null>(null);
  const reset = useResetPassword();

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault();

    if (reset.isPending) {
      return;
    }

    setRefused(null);
    reset.mutate(
      { token, username, password, passwordConfirmation },
      {
        onSuccess: () => setSearchParams({ passwordReset: 'true' }),
        onError: (error) => {
          const body = error instanceof ApiError ? error.body : undefined;
          const flags: Record<string, string> = { resetPassword: 'true', tokenSent: 'true' };

          if (body?.resetInvalid && body.message !== RESET_INVALID) {
            setRefused(String(body.message));
          } else {
            flags[body?.resetInvalid ? 'resetInvalid' : 'resetFailed'] = 'true';
          }

          setSearchParams(flags);
        },
      }
    );
  };

  return (
    <div className={styles.panelBody}>
      <div className={styles.signIn}>RESET YOUR PASSWORD</div>

      <form onSubmit={handleSubmit}>
        <div className={styles.resetNote}>
          Enter the token from the <code>Auth-ResetRequested</code> line in the log. It&apos;s valid for 15 minutes and
          can only be used once. If you set <code>XG__AUTH__RESETTOKEN</code>, enter its value instead.
        </div>

        <div className={styles.formGroup}>
          <input
            className={styles.formInput}
            type="text"
            name="token"
            placeholder="Reset token"
            aria-label="Reset token"
            autoComplete="off"
            autoCapitalize="off"
            autoFocus={true}
            value={token}
            onChange={(event) => setToken(event.target.value)}
          />
        </div>

        <div className={styles.formGroup}>
          <input
            className={styles.formInput}
            type="text"
            name="username"
            placeholder="Username"
            aria-label="Username"
            autoComplete="off"
            autoCapitalize="off"
            value={username}
            onChange={(event) => setUsername(event.target.value)}
          />
        </div>

        <div className={styles.formGroup}>
          <input
            className={styles.formInput}
            type="password"
            name="password"
            placeholder="New password"
            aria-label="New password"
            autoComplete="new-password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
          />
        </div>

        <div className={styles.formGroup}>
          <input
            className={styles.formInput}
            type="password"
            name="passwordConfirmation"
            placeholder="Confirm new password"
            aria-label="Confirm new password"
            autoComplete="new-password"
            value={passwordConfirmation}
            onChange={(event) => setPasswordConfirmation(event.target.value)}
          />
        </div>

        <button type="submit" className={styles.button} disabled={reset.isPending}>
          Reset password
        </button>

        {searchParams.get('resetFailed') === 'true' ? (
          <div className={styles.loginFailed} role="alert">
            Invalid or expired reset token
          </div>
        ) : null}

        {searchParams.get('resetInvalid') === 'true' ? (
          <div className={styles.loginFailed} role="alert">
            {RESET_INVALID}
          </div>
        ) : null}

        {refused ? (
          <div className={styles.loginFailed} role="alert">
            {refused}
          </div>
        ) : null}

        {searchParams.get('tokenUnavailable') === 'true' ? (
          <div className={styles.resetNote}>
            A new reset token wasn&apos;t written to the log. One may already be active, so check the log first.
            Restarting {INSTANCE_NAME} clears it and lets you request another.
          </div>
        ) : null}
      </form>

      <Link to={{ search: '' }} className={styles.backToLogin}>
        Back to sign in
      </Link>
    </div>
  );
}

function LoginPage() {
  const [searchParams] = useSearchParams();
  const isReset = searchParams.get('resetPassword') === 'true';
  const isTokenSent = searchParams.get('tokenSent') === 'true';

  return (
    <div className={styles.center}>
      <div className={styles.content}>
        <div className={styles.panel}>
          <div className={styles.panelHeader}>
            <Logo className={styles.logo} />
            <div className={styles.brand}>{INSTANCE_NAME}</div>
          </div>

          {!isReset ? <SignInPanel isPasswordReset={searchParams.get('passwordReset') === 'true'} /> : null}
          {isReset && !isTokenSent ? <ResetRequestPanel /> : null}
          {isReset && isTokenSent ? <ResetPanel /> : null}
        </div>
      </div>
    </div>
  );
}

export default LoginPage;
