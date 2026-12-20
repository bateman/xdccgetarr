// Sonarr's login page (frontend/src/login.html, GPL-3.0-or-later) as a React page,
// modified for XDCCGetarr on 2026-12-20: the password only (XG has no users), no
// Remember Me, password reset or SSO, and the name instead of the logo.
// modified for XDCCGetarr on 2026-12-20: XDCCGetarr's logo above the name.
// modified for XDCCGetarr on 2026-12-20: the instance name.
import React, { FormEvent, useState } from 'react';
import { ApiError } from 'Api/client';
import { useLogin } from 'Api/hooks';
import Logo from 'Components/Page/Logo';
import { INSTANCE_NAME } from 'Utilities/instance';
import styles from './LoginPage.module.css';

function LoginPage() {
  const [password, setPassword] = useState('');
  const login = useLogin();

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault();

    if (password && !login.isPending) {
      login.mutate(password);
    }
  };

  const error = login.error as ApiError | null;

  return (
    <div className={styles.center}>
      <div className={styles.content}>
        <div className={styles.panel}>
          <div className={styles.panelHeader}>
            <Logo className={styles.logo} />
            <div className={styles.brand}>{INSTANCE_NAME}</div>
          </div>

          <div className={styles.panelBody}>
            <div className={styles.signIn}>SIGN IN TO CONTINUE</div>

            <form onSubmit={handleSubmit}>
              <div className={styles.formGroup}>
                <input
                  id="password"
                  className={styles.formInput}
                  type="password"
                  name="password"
                  placeholder="Password"
                  aria-label="Password"
                  autoComplete="current-password"
                  autoFocus={true}
                  value={password}
                  onChange={(event) => setPassword(event.target.value)}
                />
              </div>

              <button className={styles.button} type="submit" disabled={login.isPending}>
                Login
              </button>

              {error ? (
                <div className={styles.loginFailed} role="alert">
                  {error.status === 401 ? 'Incorrect Password' : error.message}
                </div>
              ) : null}
            </form>
          </div>
        </div>
      </div>
    </div>
  );
}

export default LoginPage;
