// Copied from Sonarr (GPL-3.0-or-later), modified for XDCCGetarr on 2026-12-19: autoComplete new-password.
import React, { SyntheticEvent } from 'react';
import TextInput, { TextInputProps } from './TextInput';

// Prevent a user from copying (or cutting) the password from the input
function onCopy(e: SyntheticEvent) {
  e.preventDefault();
  e.nativeEvent.stopImmediatePropagation();
}

function PasswordInput(props: TextInputProps) {
  // "new-password": a browser must not fill in the password it keeps for this site
  return <TextInput autoComplete="new-password" {...props} type="password" onCopy={onCopy} />;
}

export default PasswordInput;
