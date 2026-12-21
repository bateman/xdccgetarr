/* modified for XDCCGetarr on 2026-12-20: XG's checks from GET /health; no wiki links, test buttons or info box (XG has no wiki and no log files page); the load error as an alert; the message is a card's name on phones. */
import React from 'react';
import { useHealth } from 'Api/hooks';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import Icon, { IconKind } from 'Components/Icon';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import { icons, kinds } from 'Helpers/Props';
import HealthItemLink from './HealthItemLink';
import styles from './Health.module.css';

const columns: Column[] = [
  {
    className: styles.status,
    name: 'type',
    label: '',
    isVisible: true,
  },
  {
    name: 'message',
    label: 'Message',
    isVisible: true,
  },
  {
    name: 'actions',
    label: 'Actions',
    isVisible: true,
  },
];

function Health() {
  const { data = [], error, isFetched, isFetching, isLoading } = useHealth();

  const healthIssues = !!data.length;

  return (
    <FieldSet
      legend={
        <div className={styles.legend}>
          Health

          {isFetching && !isFetched ? (
            <LoadingIndicator className={styles.loading} size={20} />
          ) : null}
        </div>
      }
    >
      {isLoading ? <LoadingIndicator /> : null}

      {error && !isFetching ? <Alert kind={kinds.DANGER}>Unable to load health</Alert> : null}

      {isFetched && !error && !healthIssues ? (
        <div className={styles.healthOk}>No issues with your configuration</div>
      ) : null}

      {healthIssues ? (
        <Table columns={columns}>
          <TableBody>
            {data.map((item) => {
              // as Sonarr's: a notice is information
              const kind: IconKind = item.type === 'error' ? kinds.DANGER : item.type === 'notice' ? kinds.INFO : kinds.WARNING;

              return (
                <TableRow key={`health${item.message}`}>
                  <TableRowCell>
                    <Icon
                      name={icons.DANGER}
                      kind={kind}
                      title={item.type === 'error' ? 'Error' : item.type === 'notice' ? 'Notice' : 'Warning'}
                    />
                  </TableRowCell>

                  <TableRowCell data-cell="name">{item.message}</TableRowCell>

                  <TableRowCell data-cell="actions">
                    <HealthItemLink source={item.source} />
                  </TableRowCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      ) : null}
    </FieldSet>
  );
}

export default Health;
