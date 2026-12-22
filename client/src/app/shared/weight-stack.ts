import { Component, computed, input } from '@angular/core';

/**
 * A selectorised weight stack: numbered plates in a frame, with the yellow pin at the chosen weight.
 * The plates above the pin (the ones that get lifted) are drawn dark.
 */
@Component({
  selector: 'app-weight-stack',
  template: `
    <figure class="stack" [attr.aria-label]="label() + ': ' + pinKg() + ' kg'">
      <svg [attr.viewBox]="'0 0 ' + W + ' ' + height()" [attr.width]="W" [attr.height]="height()" aria-hidden="true">
        <!-- frame: guide rods and top plate -->
        <rect x="18" y="0" width="4" [attr.height]="height()" class="rod" />
        <rect [attr.x]="W - 22" y="0" width="4" [attr.height]="height()" class="rod" />
        <rect x="10" y="0" [attr.width]="W - 20" height="10" rx="2" class="top" />
        <rect [attr.x]="W / 2 - 2" y="0" width="4" [attr.height]="TOP + (layout().pin + 1) * PH - 6" class="selector" />

        @for (p of layout().plates; track p.i) {
          <g [attr.transform]="'translate(0,' + (TOP + p.i * PH) + ')'">
            <rect x="26" y="1" [attr.width]="W - 52" [attr.height]="PH - 3" rx="1.5"
                  [class.lifted]="p.i <= layout().pin" class="plate" />
            <text x="34" [attr.y]="PH / 2 + 4" class="kg" [class.on]="p.i <= layout().pin">{{ p.kg }}</text>
          </g>
        }

        <g class="pin" [style.transform]="'translateY(' + (TOP + layout().pin * PH) + 'px)'">
          <rect [attr.x]="W / 2 - 10" [attr.y]="PH / 2 - 2.5" [attr.width]="W / 2 + 4" height="5" rx="2.5" class="pin-rod" />
          <circle [attr.cx]="W - 12" [attr.cy]="PH / 2" r="8" class="pin-head" />
        </g>
      </svg>
      <figcaption>
        <span class="kg-big">{{ shown() }}<span class="unit"> kg</span></span>
        <span class="what"><span class="edge" [style.background]="color()"></span>{{ label() }}</span>
      </figcaption>
    </figure>
  `,
  styles: `
    :host { display: inline-block; flex: 0 1 150px; min-width: 0; }
    .stack { margin: 0; display: flex; flex-direction: column; align-items: center; gap: 10px; }
    svg { display: block; overflow: visible; width: 100%; max-width: 150px; height: auto; }
    .rod { fill: var(--line-strong); }
    .top { fill: var(--frame); }
    .selector { fill: var(--steel); }
    .plate { fill: var(--plate-2); stroke: var(--line-strong); stroke-width: 1; }
    .plate.lifted { fill: var(--plate-on); stroke: var(--plate-on); }
    .kg { font: 700 11px var(--font); font-variation-settings: "wdth" 75; fill: var(--steel); }
    .kg.on { fill: #ffffff; }
    .pin { transition: transform 450ms cubic-bezier(0.3, 1.4, 0.5, 1); }
    .pin-rod { fill: #b98b00; }
    .pin-head { fill: var(--pin); stroke: #b98b00; stroke-width: 1.5; }
    figcaption { display: flex; flex-direction: column; align-items: center; gap: 2px; text-align: center; }
    .kg-big { font-variation-settings: "wdth" 62; font-weight: 800; font-size: 44px; line-height: 1; font-variant-numeric: tabular-nums; }
    .unit { font-size: 18px; font-weight: 600; color: var(--steel); }
    .what { display: block; font-weight: 600; font-size: 14px; line-height: 1.3; max-width: 180px; }
    .edge { display: inline-block; width: 8px; height: 8px; border-radius: 2px; margin-right: 6px; vertical-align: 1px; }
  `,
})
export class WeightStack {
  readonly pinKg = input.required<number>();
  readonly label = input('');
  readonly color = input('var(--series-0)');
  /** Highest weight the stack must show (so two stacks can share a scale). */
  readonly maxKg = input<number | null>(null);
  /** Text for the big number; defaults to the pin weight. */
  readonly display = input<string | null>(null);

  readonly W = 150;
  readonly TOP = 14;
  readonly PH = 17;

  readonly layout = computed(() => {
    const target = Math.max(this.pinKg(), 1);
    const top = Math.max(this.maxKg() ?? target * 1.35, target);
    const inc = [2.5, 5, 10, 20, 25].find(i => top / i <= 14) ?? 50;
    const count = Math.max(8, Math.ceil(top / inc));
    const plates = Array.from({ length: count }, (_, i) => ({ i, kg: Number(((i + 1) * inc).toFixed(1)) }));
    const pin = Math.min(count - 1, Math.max(0, Math.round(target / inc) - 1));
    return { plates, pin };
  });

  readonly height = computed(() => this.TOP + this.layout().plates.length * this.PH + 4);
  readonly shown = computed(() => this.display() ?? String(Number(this.pinKg().toFixed(1))));
}
