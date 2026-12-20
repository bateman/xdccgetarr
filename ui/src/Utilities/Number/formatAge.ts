// Copied from Sonarr (GPL-3.0-or-later), modified for XDCCGetarr on 2026-12-20:
// one age in seconds, as XG sends it, instead of days, hours and minutes; nothing
// for an age XG does not know.
import formatUnit from 'Utilities/Number/formatUnit';

function formatAge(ageSeconds?: number | null) {
  if (ageSeconds == null || !Number.isFinite(ageSeconds)) {
    return '';
  }

  const ageRounded = Math.round(ageSeconds / 86400);
  const ageHoursFloat = ageSeconds / 3600;
  const ageMinutesFloat = ageSeconds / 60;

  if (ageRounded < 2 && ageHoursFloat) {
    if (ageHoursFloat < 2 && ageMinutesFloat) {
      return formatUnit(ageMinutesFloat, 'minute');
    }

    return formatUnit(ageHoursFloat, 'hour', { maximumFractionDigits: 1 });
  }

  return formatUnit(ageRounded, 'day');
}

export default formatAge;
