// A card of the Stats page: a title, what it shows, the chart at a fixed height
// (chart.js fills its parent: it must be positioned and able to shrink) and a key.
import React, { ReactNode } from 'react';
import styles from './ChartContainer.module.css';

interface ChartContainerProps {
  title: string;
  description?: ReactNode;
  height?: number;
  keys?: { label: string; color: string }[];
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
              <span className={styles.swatch} style={{ backgroundColor: key.color }} />
              {key.label}
            </li>
          ))}
        </ul>
      ) : null}
    </section>
  );
}

export default ChartContainer;
