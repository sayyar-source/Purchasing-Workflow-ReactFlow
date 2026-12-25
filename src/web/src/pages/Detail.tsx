import { useCallback, useEffect, useMemo, useState } from 'react';
import { Background, Controls, ReactFlow } from '@xyflow/react';
import { api, dateTime, money, type Decision, type Detail, type DocType, type User } from '../api';
import { toFlow } from '../flow/graph';
import { nodeTypes } from '../flow/nodes';
import { StatusBadge } from './Documents';
import { OfferForm, RequestForm } from './Forms';

const actionNames: Record<string, string> = {
  started: 'Süreci başlattı', approve: 'Onayladı', reject: 'Reddetti', revise: 'Revize istedi',
  resubmit: 'Düzeltip tekrar gönderdi', condition: 'Koşul kontrol edildi', finished: 'Süreç bitti',
};

type Props = { type: DocType; id: number; users: User[]; onSwitchUser: (id: number) => void; onChanged: () => void };

export function DetailPage({ type, id, users, onSwitchUser, onChanged }: Props) {
  const [doc, setDoc] = useState<Detail>();
  const [error, setError] = useState('');
  const load = useCallback(async () => {
    try { setDoc(await api<Detail>(`/documents/${type}/${id}`)); }
    catch (e) { setError((e as Error).message); }
  }, [type, id]);
  useEffect(() => { load(); }, [load]);

  const flow = useMemo(() => {
    if (!doc) return { nodes: [], edges: [] };
    const { nodes, edges } = toFlow(doc.graph);
    const visited = new Set(doc.history.filter(h => h.round === doc.round).map(h => h.nodeId));
    return {
      nodes: nodes.map(n => ({ ...n, data: { ...n.data, state: n.id === doc.currentNodeId ? 'current' as const : visited.has(n.id) ? 'done' as const : undefined } })),
      edges,
    };
  }, [doc]);

  if (error) return <p className="alert">{error}</p>;
  if (!doc) return null;

  const { request, offer } = doc;
  const changed = async () => { await load(); onChanged(); };
  const waitingUsers = users.filter(u => doc.waitingFor.includes(u.name));
  const owner = users.find(u => u.name === (offer?.createdBy ?? request.requester));

  return (
    <>
      <div className="title-row">
        <h2>{request.item}</h2>
        <StatusBadge status={doc.status} />
        <span className="muted">{type === 'request' ? `Talep ${id}` : `Teklif ${id}`}{doc.round > 1 && `, ${doc.round}. tur`}</span>
      </div>

      <div className="columns">
        <div>
          <section className="card">
            <dl>
              <dt>Talep eden</dt><dd>{request.requester}</dd>
              <dt>Miktar</dt><dd>{request.quantity}</dd>
              <dt>Tahmini tutar</dt><dd>{money(request.estimatedAmount)}</dd>
              {request.reason && <><dt>Gerekçe</dt><dd>{request.reason}</dd></>}
              {offer && <>
                <dt>Talep</dt><dd><a href={`#/request/${request.id}`}>Talep {request.id}</a></dd>
                <dt>Tedarikçi</dt><dd>{offer.supplier}</dd>
                <dt>Teklif tutarı</dt><dd><strong>{money(offer.amount)}</strong></dd>
                {offer.description && <><dt>Açıklama</dt><dd>{offer.description}</dd></>}
              </>}
              {doc.orderId && <><dt>Sipariş</dt><dd><strong>Sipariş {doc.orderId} oluştu</strong></dd></>}
            </dl>
          </section>

          {doc.myTaskId && <DecisionPanel key={doc.myTaskId} taskId={doc.myTaskId} onDone={changed} />}

          {doc.canResubmit && <section className="card focus">
            <h3>Düzeltin ve tekrar gönderin</h3>
            <p className="quote">{doc.history.findLast(h => h.action === 'revise')?.note}</p>
            {type === 'request'
              ? <RequestForm withNote submitLabel="Tekrar gönder" initial={{ ...request, reason: request.reason ?? '' }}
                  onSubmit={async v => { await api(`/requests/${id}/resubmit`, 'POST', v); await changed(); }} />
              : <OfferForm withNote submitLabel="Tekrar gönder"
                  initial={{ requestId: request.id, supplier: offer!.supplier, amount: offer!.amount, description: offer!.description ?? '' }}
                  onSubmit={async v => { await api(`/offers/${id}/resubmit`, 'POST', v); await changed(); }} />}
          </section>}

          {doc.status === 'inProgress' && !doc.myTaskId && <SwitchTo label="Onay bekleniyor" users={waitingUsers} onSwitch={onSwitchUser} />}
          {doc.status === 'inRevision' && !doc.canResubmit && owner && <SwitchTo label="Revize bekleniyor" users={[owner]} onSwitch={onSwitchUser} />}
          {type === 'request' && doc.status === 'approved' && !doc.orderId &&
            <p className="hint">Talep onaylandı. Sıradaki adım: satın alma uzmanı <a href="#/offer">Teklifler</a> ekranından teklif açar.</p>}
        </div>

        <section className="card">
          <h3>Geçmiş</h3>
          <ol className="history">{doc.history.map(h => (
            <li key={h.id} className={h.action}>
              <div><strong>{h.nodeName}</strong> <span className="muted">{doc.round > 1 && `${h.round}. tur, `}{dateTime(h.at)}</span></div>
              <div>{h.user ? `${h.user}: ` : ''}{actionNames[h.action] ?? h.action}</div>
              {h.note && <div className="quote">{h.note}</div>}
            </li>
          ))}</ol>
        </section>
      </div>

      <section className="card">
        <h3>Süreç nerede? <span className="muted">Akış versiyonu {doc.definitionVersion}</span></h3>
        <div className="flow readonly">
          <ReactFlow nodes={flow.nodes} edges={flow.edges} nodeTypes={nodeTypes} fitView forceColorMode="light"
            nodesDraggable={false} nodesConnectable={false} elementsSelectable={false} zoomOnScroll={false} preventScrolling={false} minZoom={0.3}>
            <Background />
            <Controls showInteractive={false} />
          </ReactFlow>
        </div>
      </section>
    </>
  );
}

function SwitchTo({ label, users, onSwitch }: { label: string; users: User[]; onSwitch: (id: number) => void }) {
  return (
    <section className="card">
      <h3>{label}</h3>
      <p>{users.map(u => `${u.name} (${u.title})`).join(' veya ')}</p>
      <div className="actions">{users.map(u => <button key={u.id} onClick={() => onSwitch(u.id)}>{u.name} olarak devam et</button>)}</div>
    </section>
  );
}

function DecisionPanel({ taskId, onDone }: { taskId: number; onDone: () => Promise<void> }) {
  const [note, setNote] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const decide = async (decision: Decision) => {
    if (decision !== 'approve' && !note.trim()) {
      setError(decision === 'reject' ? 'Neden reddettiğinizi yazın.' : 'Neyin düzeltilmesini istediğinizi yazın.');
      return;
    }
    setBusy(true);
    setError('');
    try { await api(`/tasks/${taskId}/decision`, 'POST', { decision, note }); await onDone(); }
    catch (e) { setError((e as Error).message); }
    finally { setBusy(false); }
  };
  return (
    <section className="card focus">
      <h3>Kararınız</h3>
      <label>Açıklama <span className="muted">(red ve revizede zorunlu)</span>
        <textarea rows={2} value={note} onChange={e => setNote(e.target.value)} />
      </label>
      {error && <p className="alert">{error}</p>}
      <div className="actions">
        <button className="approve" disabled={busy} onClick={() => decide('approve')}>Onayla</button>
        <button className="revise" disabled={busy} onClick={() => decide('revise')}>Revize iste</button>
        <button className="reject" disabled={busy} onClick={() => decide('reject')}>Reddet</button>
      </div>
    </section>
  );
}
