import { Component, ElementRef, effect, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DecimalPipe } from '@angular/common';
import { Button } from 'primeng/button';
import { InputText } from 'primeng/inputtext';
import { catchError, map, of, Subject, switchMap } from 'rxjs';
import { CatalogInstrument, DailyClose, SkippedPrice } from '../models/instrumentModels';
import { MyBackendService } from '../services/my-backend.service';

@Component({
  selector: 'instrument-search',
  imports: [Button, InputText, DecimalPipe],
  templateUrl: './instrument-search.component.html',
})
export class InstrumentSearchComponent {
  private readonly backend = inject(MyBackendService);
  private readonly queries = new Subject<string>();
  private readonly selections = new Subject<CatalogInstrument | null>();
  private readonly canvas = viewChild<ElementRef<HTMLCanvasElement>>('chart');

  results: CatalogInstrument[] = [];
  selected: CatalogInstrument | null = null;
  searchStatus = '';
  historyStatus = '';
  skippedPrices: SkippedPrice[] = [];
  readonly history = signal<DailyClose[]>([]);

  constructor() {
    this.queries.pipe(
      switchMap(query => this.backend.searchInstruments(query).pipe(
        map(results => ({ results, status: results.length ? '' : 'No matching instruments.' })),
        catchError(() => of({ results: [], status: 'Instrument search is unavailable. Check the local backend and instrument database.' })),
      )),
      takeUntilDestroyed(),
    ).subscribe(({ results, status }) => {
      this.results = results;
      this.searchStatus = status;
    });

    this.selections.pipe(
      switchMap(instrument => instrument ? this.backend.getInstrumentHistory(instrument.id).pipe(
        map(({ prices, skipped }) => ({
          history: prices,
          skipped,
          status: prices.length ? '' : 'No valid price history is available for this instrument.',
        })),
        catchError(() => of({ history: [], skipped: [], status: 'Could not load price history. Check the local price history database.' })),
      ) : of({ history: [], skipped: [], status: '' })),
      takeUntilDestroyed(),
    ).subscribe(({ history, skipped, status }) => {
      this.history.set(history);
      this.skippedPrices = skipped;
      this.historyStatus = status;
    });

    effect(() => {
      const canvas = this.canvas()?.nativeElement;
      const history = this.history();
      if (canvas && history.length) {
        this.drawHistory(canvas, history);
      }
    });
  }

  search(value: string, event: Event) {
    event.preventDefault();
    const query = value.trim();
    if (!query) return;
    this.results = [];
    this.selected = null;
    this.selections.next(null);
    this.searchStatus = 'Searching…';
    this.queries.next(query);
  }

  select(instrument: CatalogInstrument) {
    this.selected = instrument;
    this.history.set([]);
    this.skippedPrices = [];
    this.historyStatus = 'Loading price history…';
    this.selections.next(instrument);
  }

  private drawHistory(canvas: HTMLCanvasElement, history: DailyClose[]) {
    const context = canvas.getContext('2d');
    if (!context) return;

    const { width, height } = canvas;
    const left = 90;
    const right = width - 16;
    const top = 20;
    const bottom = height - 22;
    let min = history[0].close;
    let max = min;
    for (const { close } of history) {
      min = Math.min(min, close);
      max = Math.max(max, close);
    }
    const flat = min === max;
    const firstDate = Date.parse(history[0].date);
    const duration = Date.parse(history[history.length - 1].date) - firstDate;
    const formatPrice = new Intl.NumberFormat(undefined, { maximumSignificantDigits: 5 });

    context.clearRect(0, 0, width, height);
    context.font = '16px system-ui';
    context.textAlign = 'right';
    context.textBaseline = 'middle';
    for (let step = 0; step <= 4; step++) {
      const y = top + (bottom - top) * step / 4;
      context.strokeStyle = '#94a3b855';
      context.beginPath();
      context.moveTo(left, y);
      context.lineTo(right, y);
      context.stroke();
      if (!flat || step === 2) {
        context.fillStyle = '#64748b';
        context.fillText(formatPrice.format(max - (max - min) * step / 4), left - 8, y);
      }
    }

    context.beginPath();
    history.forEach(({ date, close }, index) => {
      const x = duration ? left + (right - left) * (Date.parse(date) - firstDate) / duration : (left + right) / 2;
      const y = flat ? (top + bottom) / 2 : top + (bottom - top) * (max - close) / (max - min);
      if (history.length === 1) context.arc(x, y, 4, 0, 2 * Math.PI);
      else if (index === 0) context.moveTo(x, y);
      else context.lineTo(x, y);
    });
    context.lineWidth = 3;
    context.strokeStyle = '#06b6d4';
    context.stroke();
  }
}
