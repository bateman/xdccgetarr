import { filesize } from 'filesize';

function formatBytes(input: string | number, pad = false) {
  const size = Number(input);

  if (isNaN(size)) {
    return '';
  }

  return `${filesize(size, {
    base: 2,
    round: 1,
    pad,
  })}`;
}

export default formatBytes;
