// Renders a BPMN-style swimlane diagram from a small JSON description into an SVG string.
//
// {
//   "lanes": [{ "id": "source", "label": "Alert source", "rows": 1, "external": true }],
//   "nodes": [{ "id": "post", "lane": "source", "col": 1, "row": 0, "type": "task", "label": "Post alert" }],
//   "flows": [{ "from": "a", "to": "b", "label": "yes", "labelPos": "end" }]
// }
// A flow's label sits at its start; "labelPos": "end" puts it by the arrowhead instead.
// Node types: start, message-start, end, message-end, timer, message-catch, task, gateway, event-gateway.
// A flow between two lanes is drawn as a message flow (dashed); one inside a lane as a sequence flow (solid).
// Colours come from the page's CSS variables, so the diagram follows the light and dark theme.

const HEADER = 46;
const COL = 150;
const ROW = 78;
const LANE_TOP = 50;
const LANE_BOTTOM = 56;
const TASK_W = 128;
const TASK_H = 54;
const GATE = 22;
const EVENT = 17;

const esc = s => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

function half(node) {
  if (node.type === 'task') return [TASK_W / 2, TASK_H / 2];
  if (node.type.includes('gateway')) return [GATE, GATE];
  return [EVENT, EVENT];
}

function text(x, y, label, { anchor = 'middle', size = 11.5, cls = 'ink', weight = 400 } = {}) {
  const lines = String(label).split('\n');
  const start = y - ((lines.length - 1) * (size + 2)) / 2;
  const fill = cls === 'muted' ? 'var(--muted)' : 'var(--ink)';
  return `<text x="${x}" y="${start}" text-anchor="${anchor}" dominant-baseline="middle" font-size="${size}" font-weight="${weight}" fill="${fill}" style="paint-order:stroke;stroke:var(--surface);stroke-width:4px;stroke-linejoin:round">${lines
    .map((line, i) => `<tspan x="${x}" dy="${i === 0 ? 0 : size + 2}">${esc(line)}</tspan>`).join('')}</text>`;
}

function envelope(x, y, filled) {
  const w = 14, h = 10;
  const fill = filled ? 'var(--ink)' : 'var(--surface)';
  const flap = filled ? 'var(--surface)' : 'var(--ink)';
  return `<rect x="${x - w / 2}" y="${y - h / 2}" width="${w}" height="${h}" fill="${fill}" stroke="var(--ink)" stroke-width="1.2"/>` +
    `<path d="M${x - w / 2} ${y - h / 2} L${x} ${y + 1} L${x + w / 2} ${y - h / 2}" fill="none" stroke="${flap}" stroke-width="1.2"/>`;
}

// Which side of a node a flow leaves or enters by: 'l', 'r', 't' or 'b'.
function sideOf(node, [px, py]) {
  const dx = px - node.x, dy = py - node.y;
  if (Math.abs(dy) > Math.abs(dx)) return dy > 0 ? 'b' : 't';
  return dx > 0 ? 'r' : 'l';
}

// An event's label goes under it, unless a flow uses that side: then over it, or else to its right.
function eventLabel(node, used) {
  const size = 11;
  if (!used.has('b')) return text(node.x, node.y + EVENT + 16, node.label, { size, cls: 'muted' });
  const lines = String(node.label).split('\n').length;
  if (!used.has('t')) return text(node.x, node.y - EVENT - 10 - (lines - 1) * (size + 2) / 2, node.label, { size, cls: 'muted' });
  return text(node.x + EVENT + 6, node.y + 14, node.label, { anchor: 'start', size, cls: 'muted' });
}

// A gateway's label goes over it, unless a branch leaves by the top: then under it, or else above to its left.
function gatewayLabel(node, used) {
  const size = 11;
  const lines = String(node.label).split('\n').length;
  const lift = (lines - 1) * (size + 2) / 2;
  if (!used.has('t')) return text(node.x, node.y - GATE - 10 - lift, node.label, { size, cls: 'muted' });
  if (!used.has('b')) return text(node.x, node.y + GATE + 14 + lift, node.label, { size, cls: 'muted' });
  return text(node.x - GATE - 6, node.y - GATE - lift, node.label, { anchor: 'end', size, cls: 'muted' });
}

function drawNode(node, used) {
  const { x, y } = node;
  const stroke = 'var(--ink)';
  const circle = (r, width) => `<circle cx="${x}" cy="${y}" r="${r}" fill="var(--surface)" stroke="${stroke}" stroke-width="${width}"/>`;
  let shape = '';
  let label = '';
  switch (node.type) {
    case 'start':
      shape = circle(EVENT, 1.6);
      break;
    case 'message-start':
      shape = circle(EVENT, 1.6) + envelope(x, y, false);
      break;
    case 'end':
      shape = circle(EVENT, 3.6);
      break;
    case 'message-end':
      shape = circle(EVENT, 3.6) + envelope(x, y, true);
      break;
    case 'message-catch':
      shape = circle(EVENT, 1.4) + `<circle cx="${x}" cy="${y}" r="${EVENT - 3.5}" fill="none" stroke="${stroke}" stroke-width="1.2"/>` + envelope(x, y, false);
      break;
    case 'timer':
      shape = circle(EVENT, 1.4) + `<circle cx="${x}" cy="${y}" r="${EVENT - 3.5}" fill="none" stroke="${stroke}" stroke-width="1.2"/>` +
        `<path d="M${x} ${y} L${x} ${y - 8} M${x} ${y} L${x + 6} ${y + 2}" stroke="${stroke}" stroke-width="1.4" fill="none"/>`;
      break;
    case 'gateway':
    case 'event-gateway': {
      shape = `<path d="M${x} ${y - GATE} L${x + GATE} ${y} L${x} ${y + GATE} L${x - GATE} ${y} Z" fill="var(--surface)" stroke="${stroke}" stroke-width="1.6"/>`;
      shape += node.type === 'gateway'
        ? `<path d="M${x - 7} ${y - 7} L${x + 7} ${y + 7} M${x + 7} ${y - 7} L${x - 7} ${y + 7}" stroke="${stroke}" stroke-width="2.4"/>`
        : `<circle cx="${x}" cy="${y}" r="10" fill="none" stroke="${stroke}" stroke-width="1.1"/><circle cx="${x}" cy="${y}" r="7.5" fill="none" stroke="${stroke}" stroke-width="1.1"/>` +
          `<path d="M${x} ${y - 4.5} L${x + 4.3} ${y - 1.4} L${x + 2.7} ${y + 3.6} L${x - 2.7} ${y + 3.6} L${x - 4.3} ${y - 1.4} Z" fill="none" stroke="${stroke}" stroke-width="1.1"/>`;
      break;
    }
    case 'task':
      shape = `<rect x="${x - TASK_W / 2}" y="${y - TASK_H / 2}" width="${TASK_W}" height="${TASK_H}" rx="10" fill="var(--surface)" stroke="${stroke}" stroke-width="1.5"/>`;
      break;
    default:
      throw new Error(`Unknown BPMN node type '${node.type}' for '${node.id}'`);
  }
  if (node.label) {
    if (node.type === 'task') label = text(x, y, node.label, { size: 11.5 });
    else if (node.type.includes('gateway')) label = gatewayLabel(node, used);
    else label = eventLabel(node, used);
  }
  const body = shape + label;
  return node.link ? `<a href="${node.link}">${body}</a>` : body;
}

// The point on the node's border in a direction: 'l', 'r', 't' or 'b'.
function port(node, side) {
  const [hw, hh] = half(node);
  return { l: [node.x - hw, node.y], r: [node.x + hw, node.y], t: [node.x, node.y - hh], b: [node.x, node.y + hh] }[side];
}

function route(from, to, message, lanes) {
  if (message) {
    const down = to.y > from.y;
    const [sx, sy] = port(from, down ? 'b' : 't');
    const [tx, ty] = port(to, down ? 't' : 'b');
    if (Math.abs(sx - tx) < 1) return [[sx, sy], [tx, ty]];
    const lane = lanes.get(from.lane);
    const gapY = down ? lane.bottom - 12 : lane.top + 12;
    return [[sx, sy], [sx, gapY], [tx, gapY], [tx, ty]];
  }
  if (to.col === from.col) {
    const down = to.y > from.y;
    const [sx, sy] = port(from, down ? 'b' : 't');
    const [tx, ty] = port(to, down ? 't' : 'b');
    return [[sx, sy], [tx, ty]];
  }
  if (to.col < from.col) {
    // Back to an earlier step: under the nodes, along the bottom of the lane.
    const bottom = lanes.get(from.lane).bottom - 14;
    const [sx, sy] = port(from, 'b');
    const [tx, ty] = port(to, 'b');
    // Enter a task left of its middle, so the loop does not run into a flow leaving the task's bottom.
    const ex = to.type === 'task' ? tx - TASK_W / 4 : tx;
    return [[sx, sy], [sx, bottom], [ex, bottom], [ex, ty]];
  }
  const [tx, ty] = port(to, 'l');
  if (Math.abs(from.y - to.y) < 1) return [port(from, 'r'), [tx, ty]];
  if (from.type.includes('gateway')) {
    const [sx, sy] = port(from, to.y > from.y ? 'b' : 't');
    return [[sx, sy], [sx, ty], [tx, ty]];
  }
  const [sx, sy] = port(from, 'r');
  const mx = tx - 18;
  return [[sx, sy], [mx, sy], [mx, ty], [tx, ty]];
}

function labelAt(points, message, position) {
  const [[x1, y1], [x2, y2]] = points;
  if (position === 'end') {
    // Next to the arrowhead: for branches that share their first segment with another branch.
    const [lx, ly] = points[points.length - 1];
    return { x: lx - 12, y: ly - 9, anchor: 'end' };
  }
  if (message) {
    const vertical = points.length === 2 ? [points[0], points[1]] : [points[points.length - 2], points[points.length - 1]];
    const [[vx1, vy1], [, vy2]] = vertical;
    return { x: vx1 + 7, y: (vy1 + vy2) / 2, anchor: 'start' };
  }
  if (Math.abs(x1 - x2) < 1) return { x: x1 + 7, y: y1 + (y2 > y1 ? 14 : -14), anchor: 'start' };
  return { x: x1 + 8, y: y1 - 10, anchor: 'start' };
}

export function renderBpmn(spec) {
  const lanes = new Map();
  let top = 0;
  for (const lane of spec.lanes) {
    const rows = lane.rows ?? 1;
    const height = LANE_TOP + (rows - 1) * ROW + LANE_BOTTOM;
    lanes.set(lane.id, { ...lane, top, bottom: top + height, height });
    top += height;
  }
  const cols = Math.max(...spec.nodes.map(node => node.col)) + 1;
  const width = HEADER + 20 + cols * COL;
  const height = top;

  const nodes = new Map();
  for (const node of spec.nodes) {
    const lane = lanes.get(node.lane);
    if (!lane) throw new Error(`Node '${node.id}' is in an unknown lane '${node.lane}'`);
    nodes.set(node.id, { ...node, x: HEADER + 20 + node.col * COL + COL / 2, y: lane.top + LANE_TOP + (node.row ?? 0) * ROW });
  }

  const parts = [];
  parts.push(`<defs>
<marker id="bpmn-seq" viewBox="0 0 10 10" refX="9.5" refY="5" markerWidth="8" markerHeight="8" orient="auto-start-reverse"><path d="M0 0 L10 5 L0 10 Z" fill="var(--ink)"/></marker>
<marker id="bpmn-msg" viewBox="0 0 10 10" refX="9.5" refY="5" markerWidth="9" markerHeight="9" orient="auto-start-reverse"><path d="M0 0 L10 5 L0 10 Z" fill="var(--surface)" stroke="var(--accent)" stroke-width="1.2"/></marker>
<marker id="bpmn-msg-start" viewBox="0 0 10 10" refX="5" refY="5" markerWidth="7" markerHeight="7"><circle cx="5" cy="5" r="4" fill="var(--surface)" stroke="var(--accent)" stroke-width="1.2"/></marker>
</defs>`);

  for (const lane of lanes.values()) {
    const dash = lane.external ? ' stroke-dasharray="6 4"' : '';
    parts.push(`<rect x="0.5" y="${lane.top + 0.5}" width="${width - 1}" height="${lane.height}" fill="${lane.external ? 'var(--paper)' : 'var(--surface)'}" stroke="var(--rule-strong)"${dash}/>`);
    parts.push(`<rect x="0.5" y="${lane.top + 0.5}" width="${HEADER}" height="${lane.height}" fill="var(--tint)" stroke="var(--rule-strong)"${dash}/>`);
    const cx = HEADER / 2;
    const cy = lane.top + lane.height / 2;
    const lines = lane.label.split('\n');
    parts.push(`<text transform="rotate(-90 ${cx} ${cy})" x="${cx}" y="${cy - ((lines.length - 1) * 7)}" text-anchor="middle" dominant-baseline="middle" font-size="12" font-weight="600" fill="var(--ink)">${lines
      .map((line, i) => `<tspan x="${cx}" dy="${i === 0 ? 0 : 14}">${esc(line)}</tspan>`).join('')}</text>`);
  }

  const edgeLabels = [];
  const used = new Map([...nodes.keys()].map(id => [id, new Set()]));
  for (const flow of spec.flows) {
    const from = nodes.get(flow.from);
    const to = nodes.get(flow.to);
    if (!from || !to) throw new Error(`Flow ${flow.from} -> ${flow.to} names an unknown node`);
    const message = from.lane !== to.lane;
    const points = route(from, to, message, lanes);
    used.get(from.id).add(sideOf(from, points[0]));
    used.get(to.id).add(sideOf(to, points[points.length - 1]));
    const d = points.map(([x, y], i) => `${i === 0 ? 'M' : 'L'}${x} ${y}`).join(' ');
    parts.push(message
      ? `<path d="${d}" fill="none" stroke="var(--accent)" stroke-width="1.4" stroke-dasharray="6 4" marker-start="url(#bpmn-msg-start)" marker-end="url(#bpmn-msg)"/>`
      : `<path d="${d}" fill="none" stroke="var(--ink)" stroke-width="1.4" marker-end="url(#bpmn-seq)"/>`);
    if (flow.label) {
      const at = labelAt(points, message, flow.labelPos);
      edgeLabels.push(text(at.x, at.y, flow.label, { anchor: at.anchor, size: 10.5, cls: message ? 'ink' : 'muted', weight: message ? 600 : 400 }));
    }
  }

  for (const node of nodes.values()) parts.push(drawNode(node, used.get(node.id)));
  parts.push(...edgeLabels);

  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${width} ${height}" width="${width}" height="${height}" font-family="Segoe UI, system-ui, sans-serif">${parts.join('\n')}</svg>`;
}
