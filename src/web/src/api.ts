import type { Graph } from './flow/graph';

export type DocType = 'request' | 'offer';
export type Status = 'inProgress' | 'inRevision' | 'approved' | 'rejected';
export type Decision = 'approve' | 'reject' | 'revise';

export type User = { id: number; name: string; title: string; role: string };

export type Row = {
  instanceId: number; type: DocType; id: number; title: string; supplier: string | null; amount: number;
  owner: string; status: Status; currentStep: string; waitingFor: string[]; round: number; createdAt: string;
};

export type HistoryItem = {
  id: number; round: number; nodeId: string; nodeName: string; action: string;
  user: string | null; note: string | null; at: string;
};

export type Detail = {
  type: DocType; id: number; status: Status; round: number; currentNodeId: string; definitionVersion: number; graph: Graph;
  request: { id: number; item: string; quantity: number; estimatedAmount: number; reason: string | null; requester: string };
  offer: { id: number; supplier: string; amount: number; description: string | null; createdBy: string } | null;
  orderId: number | null; waitingFor: string[]; myTaskId: number | null; canResubmit: boolean; history: HistoryItem[];
};

export type AwaitingOffer = { id: number; item: string; quantity: number; estimatedAmount: number };
export type DesignerState = { publishedVersion: number; hasDraft: boolean; graph: Graph };

export class ApiError extends Error {
  constructor(message: string, public errors: string[] = []) { super(message); }
}

let userId = Number(localStorage.getItem('userId')) || 1;
export const getUserId = () => userId;
export function setUserId(id: number) {
  userId = id;
  localStorage.setItem('userId', String(id));
}

export async function api<T = void>(path: string, method = 'GET', body?: unknown): Promise<T> {
  let response: Response;
  try {
    response = await fetch('/api' + path, {
      method,
      headers: { 'X-User-Id': String(userId), ...(body ? { 'Content-Type': 'application/json' } : {}) },
      body: body ? JSON.stringify(body) : undefined,
    });
  } catch {
    throw new ApiError('Sunucuya ulaşılamadı. Uygulamanın çalıştığını kontrol edin.');
  }
  const text = await response.text();
  if (!response.ok) {
    let problem: { message?: string; errors?: string[] } = {};
    try { problem = JSON.parse(text); } catch { /* JSON olmayan hata */ }
    throw new ApiError(problem.message ?? `İşlem yapılamadı (${response.status}).`, Array.isArray(problem.errors) ? problem.errors : []);
  }
  return (text ? JSON.parse(text) : undefined) as T;
}

export const money = (n: number) => n.toLocaleString('tr-TR', { style: 'currency', currency: 'TRY' });
export const dateTime = (s: string) => new Date(s).toLocaleString('tr-TR', { dateStyle: 'medium', timeStyle: 'short' });
