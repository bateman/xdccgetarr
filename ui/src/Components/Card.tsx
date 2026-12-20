/* modified for XDCCGetarr on 2026-12-20: a card can link to a page (to) as well as open a modal (onPress). */
import React from 'react';
import Link, { LinkProps } from 'Components/Link/Link';
import styles from './Card.module.css';

interface CardProps
  extends Pick<LinkProps, 'aria-label' | 'onPress' | 'title' | 'to'> {
  // TODO: Consider using different properties for classname depending if it's overlaying content or not
  className?: string;
  overlayClassName?: string;
  overlayContent?: boolean;
  children: React.ReactNode;
}

function Card(props: CardProps) {
  const {
    className = styles.card,
    overlayClassName = styles.overlay,
    overlayContent = false,
    children,
    'aria-label': ariaLabel,
    onPress,
    title,
    to,
  } = props;

  if (overlayContent) {
    return (
      <div className={className}>
        <Link
          className={styles.underlay}
          aria-label={ariaLabel}
          title={title}
          to={to}
          onPress={onPress}
        />

        <div className={overlayClassName}>{children}</div>
      </div>
    );
  }

  return (
    <Link
      className={className}
      aria-label={ariaLabel}
      title={title}
      to={to}
      onPress={onPress}
    >
      {children}
    </Link>
  );
}

export default Card;
