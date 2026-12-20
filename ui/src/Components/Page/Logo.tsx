// XDCCGetarr's logo, the same drawing as public/favicon.svg (colour) and
// public/mask-icon.svg (one colour): an X on a lime disc, drawn on the grid of
// the 16 px favicon (one cell of 32 is one of its pixels).
import React from 'react';

const X =
  'M128 128H192V160H224V192H288V160H320V128H384V192H352V224H320V288H352V320H384V384H320V352H288V320H224V352H192V384H128V320H160V288H192V224H160V192H128Z';

interface LogoProps {
  className?: string;
  // one colour, the text colour, with the X cut out of the disc
  mono?: boolean;
}

function Logo({ className, mono = false }: LogoProps) {
  return (
    <svg className={className} viewBox="0 0 512 512" aria-hidden={true}>
      {mono ? (
        <path
          fill="currentColor"
          fillRule="evenodd"
          d={`M0 256a256 256 0 1 0 512 0a256 256 0 1 0 -512 0Z${X}`}
        />
      ) : (
        <>
          <circle cx="256" cy="256" r="256" fill="#719d00" />
          <circle cx="256" cy="256" r="224" fill="#b6e630" />
          <path fill="#121904" d={X} />
        </>
      )}
    </svg>
  );
}

export default Logo;
