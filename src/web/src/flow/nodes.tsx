import { Handle, Position, type NodeProps } from '@xyflow/react';
import { approvers, ops, type StepNode, type StepType } from './graph';

const typeNames: Record<StepType, string> = {
  start: 'Başlangıç', approval: 'Onay', condition: 'Koşul', revision: 'Revize', end: 'Bitiş',
};

function describe({ type, data }: NodeProps<StepNode>) {
  if (type === 'approval') return approvers[data.approver ?? ''] ?? 'Onaycı seçin';
  if (type === 'condition')
    return data.field && data.op && data.value != null
      ? `${data.field === 'amount' ? 'Tutar' : 'Miktar'} ${ops[data.op]} ${data.value.toLocaleString('tr-TR')}`
      : 'Koşulu girin';
  if (type === 'revision') return 'Düzeltip tekrar gönderir';
  return null;
}

function Out({ id, position, label }: { id: string; position: Position; label: string }) {
  return (
    <>
      <Handle id={id} type="source" position={position} className={`out-${id}`} title={`${label} okunu buradan çekin`} />
      <span className={`handle-label ${position} out-${id}`}>{label}</span>
    </>
  );
}

function Step(props: NodeProps<StepNode>) {
  const { type, data, selected } = props;
  const detail = describe(props);
  const inPosition = type === 'revision' ? Position.Top : data.result === 'rejected' ? Position.Bottom : Position.Left;
  return (
    <div className={`step step-${type} ${data.result ?? ''} ${data.state ?? ''} ${selected ? 'selected' : ''}`}>
      {type !== 'start' && <Handle type="target" position={inPosition} />}
      <small>{typeNames[type]}</small>
      <strong>{data.name || 'Adsız'}</strong>
      {detail && <span>{detail}</span>}
      {type === 'start' && <Out id="next" position={Position.Right} label="" />}
      {type === 'approval' && <>
        <Out id="approve" position={Position.Right} label="Onayla" />
        <Out id="reject" position={Position.Top} label="Reddet" />
        <Out id="revise" position={Position.Bottom} label="Revize" />
      </>}
      {type === 'condition' && <>
        <Out id="true" position={Position.Right} label="Evet" />
        <Out id="false" position={Position.Bottom} label="Hayır" />
      </>}
      {type === 'revision' && <Out id="resubmit" position={Position.Left} label="Tekrar gönder" />}
    </div>
  );
}

export const nodeTypes = { start: Step, approval: Step, condition: Step, revision: Step, end: Step };
