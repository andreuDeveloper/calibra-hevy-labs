import { Component, DestroyRef, ElementRef, afterNextRender, computed, inject, input, signal } from '@angular/core';
import { fmtDate } from '../core/format';
import { t } from '../core/i18n';

export interface ChartPoint {
  date: string;
  value: number;
  label?: string;
  hollow?: boolean;
}

export interface ChartSeries {
  name: string;
  color: string;
  points: ChartPoint[];
  dashed?: boolean;
}

interface Plotted extends ChartPoint {
  x: number;
  y: number;
  series: string;
  color: string;
}

/** Small dependency-free SVG line chart of values over time. */
@Component({
  selector: 'app-chart',
  template: `
    @if (layout(); as l) {
      <div class="wrap">
        <svg [attr.viewBox]="'0 0 ' + W() + ' ' + H" [attr.width]="W()" [attr.height]="H" role="img" [attr.aria-label]="ariaLabel()">
          @for (t of l.yTicks; track t.v) {
            <line [attr.x1]="PAD_L" [attr.x2]="W() - PAD_R" [attr.y1]="t.y" [attr.y2]="t.y" class="grid" />
            <text [attr.x]="PAD_L - 6" [attr.y]="t.y + 4" text-anchor="end" class="axis">{{ t.v }}</text>
          }
          @for (t of l.xTicks; track t.x) {
            <text [attr.x]="t.x" [attr.y]="H - 6" text-anchor="middle" class="axis">{{ t.label }}</text>
          }
          @for (s of l.lines; track s.name) {
            <polyline [attr.points]="s.path" fill="none" [attr.stroke]="s.color" stroke-width="2"
                      [attr.stroke-dasharray]="s.dashed ? '5 4' : null" vector-effect="non-scaling-stroke" />
          }
          @for (p of l.points; track $index) {
            <circle [attr.cx]="p.x" [attr.cy]="p.y" [attr.r]="hover() === p ? 5 : 3.2"
                    [attr.fill]="p.hollow ? 'var(--plate)' : p.color" [attr.stroke]="p.color" stroke-width="1.5"
                    (mouseenter)="hover.set(p)" (mouseleave)="hover.set(null)" (click)="hover.set(p)" />
          }
        </svg>
        @if (hover(); as h) {
          <div class="tip" [style.left.%]="(h.x / W()) * 100" [style.top.%]="(h.y / H) * 100">
            <strong>{{ h.value }} {{ unit() }}</strong>, {{ h.series }}<br />
            <span class="muted">{{ fmt(h.date) }}{{ h.label ? ', ' + h.label : '' }}</span>
          </div>
        }
      </div>
      @if (series().length > 1) {
        <div class="legend">
          @for (s of series(); track s.name) {
            <span class="row small"><span class="dot" [style.background]="s.color"></span>{{ s.name }}</span>
          }
        </div>
      }
    } @else {
      <div class="empty small">Not enough data to draw a chart yet.</div>
    }
  `,
  styles: `
    .wrap { position: relative; }
    svg { width: 100%; height: 220px; display: block; overflow: visible; }
    :host { display: block; }
    .grid { stroke: var(--line); stroke-width: 1; vector-effect: non-scaling-stroke; }
    .axis { fill: var(--steel); font-size: 11px; font-variation-settings: "wdth" 75; font-weight: 600; }
    circle { cursor: pointer; }
    .tip {
      position: absolute; transform: translate(-50%, -120%); pointer-events: none;
      background: var(--plate); border: 1px solid var(--line); border-radius: var(--r);
      padding: 6px 8px; font-size: 0.8rem; white-space: nowrap; box-shadow: 0 2px 0 var(--line); z-index: 2;
    }
    .legend { display: flex; flex-wrap: wrap; gap: 12px; margin-top: 8px; }
  `,
})
export class Chart {
  readonly series = input.required<ChartSeries[]>();
  readonly unit = input('kg');
  readonly ariaLabel = input(t('Progress chart'));
  readonly hover = signal<Plotted | null>(null);

  readonly W = signal(640);
  readonly H = 220;
  readonly PAD_L = 40;
  readonly PAD_R = 10;
  private readonly PAD_T = 10;
  private readonly PAD_B = 24;

  fmt = (d: string) => fmtDate(d);

  constructor() {
    const el = inject(ElementRef<HTMLElement>).nativeElement as HTMLElement;
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      const ro = new ResizeObserver(() => this.W.set(Math.max(280, Math.round(el.clientWidth))));
      ro.observe(el);
      destroy.onDestroy(() => ro.disconnect());
    });
  }

  readonly layout = computed(() => {
    const all = this.series().flatMap(s => s.points);
    if (all.length < 2) return null;
    const times = all.map(p => new Date(p.date).getTime());
    const t0 = Math.min(...times);
    const t1 = Math.max(...times);
    const narrow = this.W() < 480;
    const values = all.map(p => p.value);
    let v0 = Math.min(...values);
    let v1 = Math.max(...values);
    const pad = Math.max((v1 - v0) * 0.1, 1);
    v0 = Math.max(0, v0 - pad);
    v1 = v1 + pad;

    const x = (t: number) => this.PAD_L + ((t - t0) / Math.max(1, t1 - t0)) * (this.W() - this.PAD_L - this.PAD_R);
    const y = (v: number) => this.PAD_T + (1 - (v - v0) / (v1 - v0)) * (this.H - this.PAD_T - this.PAD_B);

    const step = niceStep((v1 - v0) / 4);
    const yTicks = [];
    for (let v = Math.ceil(v0 / step) * step; v <= v1; v += step) yTicks.push({ v: Math.round(v * 10) / 10, y: y(v) });

    const xTicks = [];
    const n = narrow ? 2 : 4;
    for (let i = 0; i <= n; i++) {
      const t = t0 + ((t1 - t0) * i) / n;
      xTicks.push({ x: x(t), label: fmtDate(new Date(t).toISOString(), true) });
    }

    const lines = this.series().map(s => {
      const sorted = [...s.points].sort((a, b) => a.date.localeCompare(b.date));
      return { name: s.name, color: s.color, dashed: s.dashed, path: sorted.map(p => `${x(new Date(p.date).getTime())},${y(p.value)}`).join(' ') };
    });
    const points: Plotted[] = this.series().flatMap(s =>
      s.points.map(p => ({ ...p, x: x(new Date(p.date).getTime()), y: y(p.value), series: s.name, color: s.color })),
    );
    return { yTicks, xTicks, lines, points };
  });
}

function niceStep(raw: number): number {
  const exp = Math.pow(10, Math.floor(Math.log10(Math.max(raw, 0.1))));
  const f = raw / exp;
  return (f < 1.5 ? 1 : f < 3 ? 2 : f < 7 ? 5 : 10) * exp;
}

export const seriesColor = (i: number) => `var(--series-${i % 6})`;
