/* modified for XDCCGetarr on 2026-12-20: only isIOS, read from the user agent without mobile-detect (the modal needs nothing else). */
export function isIOS() {
  const { userAgent, maxTouchPoints } = window.navigator;

  // iPadOS reports itself as a Mac, but a Mac has no touch screen
  return (
    /iPad|iPhone|iPod/.test(userAgent) ||
    (/Macintosh/.test(userAgent) && maxTouchPoints > 1)
  );
}
