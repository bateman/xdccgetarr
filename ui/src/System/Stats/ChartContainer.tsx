// A card of the Stats page: a title, what it shows, the chart at a fixed height
// (chart.js fills its parent: it must be positioned and able to shrink) and a key.
import React, { ReactNode } from 'react';
import styles from './ChartContainer.module.css';

interface ChartContainerProps {
  title: string;
  description?: ReactNode;
  height?: number;
  // a hatched key is the swatch of the XG off bands
  keys?: { label: string; color: string; hatched?: boolean }[];
  children: ReactNode;
}

function ChartContainer({ title, description, height = 260, keys, children }: ChartContainerProps) {
  return (
    <section className={styles.container} aria-label={title}>
      <div className={styles.header}>
        <h2 className={styles.title}>{title}</h2>
        {description ? <div className={styles.description}>{description}</div> : null}
      </div>

      <div className={styles.chart} style={{ height }}>
        {children}
      </div>

      {keys && keys.length > 0 ? (
        <ul className={styles.keys}>
          {keys.map((key) => (
            <li key={key.label} className={styles.key}>
              <span
                className={styles.swatch}
                style={
                  key.hatched
                    ? { background: `repeating-linear-gradient(-45deg, ${key.color} 0 1px, transparent 1px 4px)` }
                    : { backgroundColor: key.color }
                }
              />
              {key.label}
            </li>
          ))}
        </ul>
      ) : null}
    </section>
  );
}

export default ChartContainer;
