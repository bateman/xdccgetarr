import React from 'react';

/**
 * Release names have no spaces. A <wbr> after every . _ - lets them wrap there instead of
 * in the middle of a word, and copying the name still gives it unchanged.
 */
export default function breakableName(name: string): React.ReactNode[] {
  return name.split(/([._-])/).map((part, index) =>
    index % 2 === 1 ? (
      <React.Fragment key={index}>
        {part}
        <wbr />
      </React.Fragment>
    ) : (
      part
    )
  );
}
