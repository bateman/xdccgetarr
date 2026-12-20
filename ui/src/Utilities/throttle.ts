// Calls fn at once, then at most once every wait milliseconds while calls keep coming,
// and once more after the last call: as lodash's throttle with its default options.

export default function throttle(fn: () => void, wait: number): () => void {
  let last = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;

  return () => {
    const remaining = wait - (Date.now() - last);

    if (remaining <= 0) {
      if (timer !== undefined) {
        clearTimeout(timer);
        timer = undefined;
      }

      last = Date.now();
      fn();
    } else if (timer === undefined) {
      timer = setTimeout(() => {
        timer = undefined;
        last = Date.now();
        fn();
      }, remaining);
    }
  };
}
