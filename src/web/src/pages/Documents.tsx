import { useCallback, useEffect, useState } from 'react';
import { api, dateTime, money, type AwaitingOffer, type DocType, type Row, type Status, type User } from '../api';
import { OfferForm, RequestForm } from './Forms';

const statusNames: Record<Status, string> = {
  inProgress: 'Onayda', inRevision: 'Revizede', approved: 'Onaylandı', rejected: 'Reddedildi',
};
export const StatusBadge = ({ status }: { status: Status }) => <span className={`badge ${status}`}>{statusNames[status]}</span>;

const views = {
  inbox: { title: 'Görevlerim', empty: 'Sizi bekleyen bir onay veya revize yok.' },
  request: { title: 'Talepler', empty: 'Henüz talep yok.' },
  offer: { title: 'Teklifler', empty: 'Henüz teklif yok.' },
};

export function DocumentList({ view, user }: { view: 'inbox' | DocType; user: User }) {
  const [rows, setRows] = useState<Row[]>();
  const [awaiting, setAwaiting] = useState<AwaitingOffer[]>([]);
  const [creating, setCreating] = useState(false);
  const [error, setError] = useState('');

  const load = useCallback(() => {
    api<Row[]>(view === 'inbox' ? '/inbox' : `/documents/${view}`).then(setRows).catch(e => setError(e.message));
    if (view === 'offer') api<AwaitingOffer[]>('/requests/awaiting-offer').then(setAwaiting).catch(e => setError(e.message));
  }, [view]);
  useEffect(load, [load]);

  const { title, empty } = views[view] ?? views.inbox;
  const canOffer = user.role === 'purchasingOfficer';
  const open = (type: DocType) => (id: number) => { location.hash = `#/${type}/${id}`; };

  return (
    <>
      <div className="title-row">
        <h2>{title}</h2>
        {view === 'request' && !creating && <button className="primary" onClick={() => setCreating(true)}>Talep aç</button>}
        {view === 'offer' && !creating && canOffer && awaiting.length > 0 &&
          <button className="primary" onClick={() => setCreating(true)}>Teklif aç</button>}
      </div>
      {error && <p className="alert">{error}</p>}
      {view === 'offer' && awaiting.length > 0 && !canOffer &&
        <p className="hint">Teklif bekleyen {awaiting.length} talep var. Teklif açmak için sağ üstten bir satın alma uzmanı seçin.</p>}
      {view === 'offer' && awaiting.length === 0 && canOffer &&
        <p className="hint">Teklif açılabilecek onaylı talep yok.</p>}

      {creating && view === 'request' && <section className="card">
        <h3>Yeni talep</h3>
        <RequestForm submitLabel="Onaya gönder" onCancel={() => setCreating(false)}
          onSubmit={async v => open('request')((await api<{ id: number }>('/requests', 'POST', v)).id)} />
      </section>}
      {creating && view === 'offer' && <section className="card">
        <h3>Yeni teklif</h3>
        <OfferForm requests={awaiting} submitLabel="Onaya gönder" onCancel={() => setCreating(false)}
          onSubmit={async v => open('offer')((await api<{ id: number }>('/offers', 'POST', v)).id)} />
      </section>}

      {rows?.length === 0 && <p className="empty">{empty}</p>}
      {!!rows?.length && <div className="table-wrap"><table>
        <thead><tr>
          <th>Belge</th><th>Açan</th><th className="num">Tutar</th><th>Durum</th><th>Adım</th><th>Kimde</th><th>Tarih</th>
        </tr></thead>
        <tbody>{rows.map(r => (
          <tr key={r.instanceId} onClick={() => open(r.type)(r.id)}>
            <td><a href={`#/${r.type}/${r.id}`}>{r.title}</a><small>{r.type === 'request' ? `Talep ${r.id}` : `Teklif ${r.id}, ${r.supplier}`}</small></td>
            <td>{r.owner}</td>
            <td className="num">{money(r.amount)}</td>
            <td><StatusBadge status={r.status} /></td>
            <td>{r.currentStep}</td>
            <td>{r.waitingFor.join(' veya ') || '–'}</td>
            <td>{dateTime(r.createdAt)}</td>
          </tr>
        ))}</tbody>
      </table></div>}
    </>
  );
}
