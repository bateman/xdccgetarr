// Copied from Sonarr (GPL-3.0-or-later), modified for XDCCGetarr on 2026-12-20:
// English, as the rest of the interface, instead of moment's locale.
interface FormatUnitOptions {
  maximumFractionDigits?: number;
  unitDisplay?: 'long' | 'short' | 'narrow';
}

function formatUnit(
  value: number,
  unit: 'second' | 'minute' | 'hour' | 'day',
  { maximumFractionDigits = 0, unitDisplay = 'long' }: FormatUnitOptions = {}
) {
  return new Intl.NumberFormat('en', {
    style: 'unit',
    unit,
    unitDisplay,
    maximumFractionDigits,
  }).format(value);
}

export default formatUnit;
