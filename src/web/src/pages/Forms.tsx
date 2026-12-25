import { useState, type FormEvent, type ReactNode } from 'react';
import type { AwaitingOffer } from '../api';

export type RequestValues = { item: string; quantity: number; estimatedAmount: number; reason: string; note?: string };
export type OfferValues = { requestId: number; supplier: string; amount: number; description: string; note?: string };

type Common<T> = { submitLabel: string; onSubmit: (v: T) => Promise<void>; onCancel?: () => void; withNote?: boolean };

function FormShell({ submitLabel, onCancel, submit, withNote, children }:
  { submitLabel: string; onCancel?: () => void; submit: (d: FormData) => Promise<void>; withNote?: boolean; children: ReactNode }) {
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const onSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setBusy(true);
    setError('');
    try { await submit(new FormData(e.currentTarget)); }
    catch (err) { setError((err as Error).message); setBusy(false); }
  };
  return (
    <form onSubmit={onSubmit} className="form">
      {children}
      {withNote && <label className="full">Ne düzelttiniz?<input name="note" placeholder="İsteğe bağlı" /></label>}
      {error && <p className="alert full">{error}</p>}
      <div className="actions full">
        <button className="primary" disabled={busy}>{submitLabel}</button>
        {onCancel && <button type="button" onClick={onCancel}>Vazgeç</button>}
      </div>
    </form>
  );
}

const text = (d: FormData, key: string) => String(d.get(key) ?? '');

export function RequestForm({ initial, onSubmit, ...shell }: Common<RequestValues> & { initial?: RequestValues }) {
  return (
    <FormShell {...shell} submit={d => onSubmit({
      item: text(d, 'item'), quantity: Number(d.get('quantity')), estimatedAmount: Number(d.get('estimatedAmount')),
      reason: text(d, 'reason'), note: text(d, 'note'),
    })}>
      <label className="full">Ürün veya hizmet<input name="item" required defaultValue={initial?.item} autoFocus /></label>
      <label>Miktar<input name="quantity" type="number" min={1} step={1} required defaultValue={initial?.quantity ?? 1} /></label>
      <label>Tahmini tutar (TL)<input name="estimatedAmount" type="number" min={0.01} step={0.01} required defaultValue={initial?.estimatedAmount} /></label>
      <label className="full">Gerekçe<textarea name="reason" rows={2} defaultValue={initial?.reason} /></label>
    </FormShell>
  );
}

export function OfferForm({ initial, requests, onSubmit, ...shell }: Common<OfferValues> & { initial?: OfferValues; requests?: AwaitingOffer[] }) {
  return (
    <FormShell {...shell} submit={d => onSubmit({
      requestId: initial?.requestId ?? Number(d.get('requestId')), supplier: text(d, 'supplier'), amount: Number(d.get('amount')),
      description: text(d, 'description'), note: text(d, 'note'),
    })}>
      {requests && <label className="full">Onaylı talep<select name="requestId">
        {requests.map(r => <option key={r.id} value={r.id}>Talep {r.id}: {r.item}, {r.quantity} adet</option>)}
      </select></label>}
      <label>Tedarikçi<input name="supplier" required defaultValue={initial?.supplier} autoFocus /></label>
      <label>Teklif tutarı (TL)<input name="amount" type="number" min={0.01} step={0.01} required defaultValue={initial?.amount} /></label>
      <label className="full">Açıklama<textarea name="description" rows={2} defaultValue={initial?.description} /></label>
    </FormShell>
  );
}
