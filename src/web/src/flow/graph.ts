import type { Edge, Node } from '@xyflow/react';
import type { DocType } from '../api';

// Sunucudaki WorkflowGraph ile aynı yapı
export type StepType = 'start' | 'approval' | 'condition' | 'revision' | 'end';
export type GraphNode = {
  id: string; type: StepType; name: string; x: number; y: number;
  approver?: string; field?: string; op?: string; value?: number | null; result?: 'approved' | 'rejected';
};
export type Graph = { nodes: GraphNode[]; edges: { from: string; on: string; to: string }[] };

export type StepData = Omit<GraphNode, 'id' | 'type' | 'x' | 'y'> & { state?: 'current' | 'done' };
export type StepNode = Node<StepData, StepType>;

export const approvers: Record<string, string> = {
  RequesterManager: 'Talep edenin amiri',
  'Role:PurchasingOfficer': 'Satın alma uzmanı',
  'Role:PurchasingManager': 'Satın alma müdürü',
  'Role:TopManager': 'Üst yönetici',
};

export const fields: Record<DocType, Record<string, string>> = {
  request: { amount: 'Tahmini tutar', quantity: 'Miktar' },
  offer: { amount: 'Teklif tutarı', quantity: 'Miktar' },
};
export const ops: Record<string, string> = { '<=': 'en fazla', '<': 'küçük', '>=': 'en az', '>': 'büyük', '=': 'eşit' };

export const outcomeColor: Record<string, string> = {
  next: '#5b6f6d', approve: '#1c7c54', true: '#1c7c54', reject: '#b3372f', false: '#a8660b', revise: '#6a4fb3', resubmit: '#6a4fb3',
};

export function makeEdge(from: string, on: string, to: string): Edge {
  const color = outcomeColor[on] ?? '#5b6f6d';
  return {
    id: `${from}-${on}`, source: from, sourceHandle: on, target: to, type: 'smoothstep',
    style: { stroke: color, strokeWidth: 1.8 },
    markerEnd: { type: 'arrowclosed' as never, color, width: 16, height: 16 },
  };
}

export function toFlow(graph: Graph): { nodes: StepNode[]; edges: Edge[] } {
  return {
    nodes: graph.nodes.map(({ id, type, x, y, ...data }) => ({ id, type, position: { x, y }, data })),
    edges: graph.edges.map(e => makeEdge(e.from, e.on, e.to)),
  };
}

export function toGraph(nodes: StepNode[], edges: Edge[]): Graph {
  return {
    nodes: nodes.map(n => {
      const { state: _, ...data } = n.data;
      return { id: n.id, type: n.type!, x: Math.round(n.position.x), y: Math.round(n.position.y), ...data };
    }),
    edges: edges.map(e => ({ from: e.source, on: e.sourceHandle!, to: e.target })),
  };
}
