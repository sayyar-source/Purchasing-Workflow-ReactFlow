import { useCallback, useEffect, useRef, useState, type DragEvent } from 'react';
import {
  Background, Controls, ReactFlow, ReactFlowProvider, useEdgesState, useNodesState, useReactFlow,
  type Connection, type Edge,
} from '@xyflow/react';
import { api, ApiError, type DesignerState, type DocType, type User } from '../api';
import { approvers, fields, makeEdge, ops, toFlow, toGraph, type StepData, type StepNode, type StepType } from '../flow/graph';
import { nodeTypes } from '../flow/nodes';

type PaletteItem = { type: StepType; label: string; help: string; data: StepData };
const palette: PaletteItem[] = [
  { type: 'start', label: 'Başlangıç', help: 'Akışta bir tane olur', data: { name: 'Başlangıç' } },
  { type: 'approval', label: 'Onay', help: 'Onayla, reddet, revize iste', data: { name: 'Yeni onay' } },
  { type: 'condition', label: 'Koşul', help: 'Tutar veya miktara göre ayrılır', data: { name: 'Yeni koşul', field: 'amount', op: '<=' } },
  { type: 'revision', label: 'Revize', help: 'Belgeyi açana geri döner', data: { name: 'Revize' } },
  { type: 'end', label: 'Bitiş: onaylandı', help: 'Süreç olumlu biter', data: { name: 'Onaylandı', result: 'approved' } },
  { type: 'end', label: 'Bitiş: reddedildi', help: 'Süreç olumsuz biter', data: { name: 'Reddedildi', result: 'rejected' } },
];

export function Designer({ user }: { user: User }) {
  const [type, setType] = useState<DocType>('request');
  return (
    <ReactFlowProvider key={type}>
      <Canvas type={type} onType={setType} canEdit={user.role === 'admin'} />
    </ReactFlowProvider>
  );
}

type Message = { ok: boolean; text: string; errors?: string[] };

function Canvas({ type, onType, canEdit }: { type: DocType; onType: (t: DocType) => void; canEdit: boolean }) {
  const [nodes, setNodes, onNodesChange] = useNodesState<StepNode>([]);
  const [edges, setEdges, onEdgesChange] = useEdgesState<Edge>([]);
  const [info, setInfo] = useState<DesignerState>();
  const [saved, setSaved] = useState('');
  const [message, setMessage] = useState<Message>();
  const { screenToFlowPosition, fitView } = useReactFlow();
  const canvas = useRef<HTMLDivElement>(null);

  const load = useCallback(async () => {
    const state = await api<DesignerState>(`/designer/${type}`);
    const flow = toFlow(state.graph);
    setInfo(state);
    setNodes(flow.nodes);
    setEdges(flow.edges);
    setSaved(JSON.stringify(toGraph(flow.nodes, flow.edges)));
    setTimeout(() => fitView({ padding: '40px' }), 50);
  }, [type, setNodes, setEdges, fitView]);
  useEffect(() => { load().catch(e => setMessage({ ok: false, text: e.message })); }, [load]);

  const graph = toGraph(nodes, edges);
  const dirty = !!info && JSON.stringify(graph) !== saved;
  const selected = nodes.filter(n => n.selected);
  const node = selected.length === 1 ? selected[0] : undefined;

  const add = (item: PaletteItem, at: { x: number; y: number }) => {
    const position = screenToFlowPosition(at);
    const id = `${item.type}-${crypto.randomUUID().slice(0, 8)}`;
    setNodes(ns => [
      ...ns.map(n => ({ ...n, selected: false })),
      { id, type: item.type, position: { x: position.x - 95, y: position.y - 35 }, data: { ...item.data }, selected: true },
    ]);
  };
  const onDrop = (e: DragEvent) => {
    e.preventDefault();
    const item = palette[Number(e.dataTransfer.getData('application/step') || -1)];
    if (item && canEdit) add(item, { x: e.clientX, y: e.clientY });
  };
  const addToCenter = (item: PaletteItem) => {
    const r = canvas.current!.getBoundingClientRect();
    add(item, { x: r.x + r.width / 2, y: r.y + r.height / 2 });
  };

  // Her çıkıştan tek ok çıkar: yenisi eskisinin yerini alır.
  const onConnect = (c: Connection) => {
    const edge = makeEdge(c.source, c.sourceHandle!, c.target);
    setEdges(es => [...es.filter(e => e.id !== edge.id), edge]);
  };

  const patch = (data: Partial<StepData>) =>
    setNodes(ns => ns.map(n => (n.id === node?.id ? { ...n, data: { ...n.data, ...data } } : n)));
  const remove = () => {
    setNodes(ns => ns.filter(n => n.id !== node?.id));
    setEdges(es => es.filter(e => e.source !== node?.id && e.target !== node?.id));
  };

  const run = async (work: () => Promise<Message>) => {
    try { setMessage(await work()); }
    catch (e) { setMessage({ ok: false, text: (e as Error).message, errors: e instanceof ApiError ? e.errors : [] }); }
  };
  const check = () => run(async () => {
    const errors = await api<string[]>(`/designer/${type}/validate`, 'POST', graph);
    return errors.length ? { ok: false, text: 'Akışta düzeltilecekler var.', errors } : { ok: true, text: 'Akış yayınlanabilir.' };
  });
  const saveDraft = () => run(async () => {
    await api(`/designer/${type}/draft`, 'PUT', graph);
    setSaved(JSON.stringify(graph));
    setInfo(i => i && { ...i, hasDraft: true });
    return { ok: true, text: 'Taslak kaydedildi. Yayınlayana kadar yeni belgeler eski akışı kullanır.' };
  });
  const publish = () => run(async () => {
    const { version } = await api<{ version: number }>(`/designer/${type}/publish`, 'POST', graph);
    await load();
    return { ok: true, text: `Versiyon ${version} yayınlandı. Yeni belgeler bu akışı kullanacak, başlamış olanlar eskisiyle bitecek.` };
  });
  const discard = () => run(async () => {
    if (info?.hasDraft) await api(`/designer/${type}/draft`, 'DELETE');
    await load();
    return { ok: true, text: 'Yayındaki akışa dönüldü.' };
  });

  return (
    <div className="designer">
      <div className="toolbar">
        <div className="tabs">
          <button aria-pressed={type === 'request'} onClick={() => onType('request')}>Talep akışı</button>
          <button aria-pressed={type === 'offer'} onClick={() => onType('offer')}>Teklif akışı</button>
        </div>
        {info && <span className="muted">
          Yayında: versiyon {info.publishedVersion}{info.hasDraft && ', taslak var'}{dirty && ', kaydedilmemiş değişiklik var'}
        </span>}
        <div className="actions">
          <button onClick={check}>Kontrol et</button>
          <button onClick={discard} disabled={!canEdit || !(dirty || info?.hasDraft)}>Değişiklikleri sil</button>
          <button onClick={saveDraft} disabled={!canEdit || !dirty}>Taslağı kaydet</button>
          <button className="primary" onClick={publish} disabled={!canEdit || !(dirty || info?.hasDraft)}>Yayınla</button>
        </div>
      </div>
      {!canEdit && <p className="hint">Akışı değiştirmek için sağ üstten Deniz Koç’u (Sistem Yöneticisi) seçin.</p>}
      {message && <div className={message.ok ? 'notice' : 'alert'} role="status">
        {message.text}
        {!!message.errors?.length && <ul>{message.errors.map(e => <li key={e}>{e}</li>)}</ul>}
      </div>}

      <div className="workspace">
        <aside>
          <h3>Kutular</h3>
          <p className="muted">Çizime sürükleyin veya tıklayın.</p>
          {palette.map((item, i) => (
            <button key={item.label} className={`palette step-${item.type} ${item.data.result ?? ''}`} disabled={!canEdit}
              draggable={canEdit} onClick={() => addToCenter(item)}
              onDragStart={e => { e.dataTransfer.setData('application/step', String(i)); e.dataTransfer.effectAllowed = 'move'; }}>
              <strong>{item.label}</strong><span>{item.help}</span>
            </button>
          ))}
        </aside>

        <div className="flow" ref={canvas} onDrop={onDrop} onDragOver={e => { e.preventDefault(); e.dataTransfer.dropEffect = 'move'; }}>
          <ReactFlow nodes={nodes} edges={edges} nodeTypes={nodeTypes} onNodesChange={onNodesChange} onEdgesChange={onEdgesChange}
            onConnect={onConnect} forceColorMode="light" minZoom={0.3} snapToGrid snapGrid={[10, 10]}
            nodesDraggable={canEdit} nodesConnectable={canEdit} deleteKeyCode={canEdit ? ['Delete', 'Backspace'] : null}>
            <Background gap={20} />
            <Controls showInteractive={false} />
          </ReactFlow>
        </div>

        <aside>
          <h3>Ayarlar</h3>
          {!node && <p className="muted">Ayarlarını görmek için bir kutuya tıklayın. Kutuları bağlamak için renkli noktadan diğer kutuya ok çekin. Bir oku silmek için tıklayıp Delete’e basın.</p>}
          {node && <fieldset disabled={!canEdit} className="settings">
            <label>Ad<input value={node.data.name} onChange={e => patch({ name: e.target.value })} /></label>
            {node.type === 'approval' && <label>Kim onaylayacak?
              <select value={node.data.approver ?? ''} onChange={e => patch({ approver: e.target.value || undefined })}>
                <option value="">Seçin</option>
                {Object.entries(approvers).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
              </select>
            </label>}
            {node.type === 'condition' && <>
              <label>Alan<select value={node.data.field} onChange={e => patch({ field: e.target.value })}>
                {Object.entries(fields[type]).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
              </select></label>
              <label>Karşılaştırma<select value={node.data.op} onChange={e => patch({ op: e.target.value })}>
                {Object.entries(ops).map(([k, v]) => <option key={k} value={k}>{v} ({k})</option>)}
              </select></label>
              <label>Değer<input type="number" step="any" value={node.data.value ?? ''}
                onChange={e => patch({ value: e.target.value === '' ? undefined : Number(e.target.value) })} /></label>
            </>}
            {node.type === 'end' && <label>Sonuç
              <select value={node.data.result} onChange={e => patch({ result: e.target.value as StepData['result'] })}>
                <option value="approved">Onaylandı</option><option value="rejected">Reddedildi</option>
              </select>
            </label>}
            <button type="button" className="reject" onClick={remove}>Kutuyu sil</button>
          </fieldset>}
        </aside>
      </div>
    </div>
  );
}
