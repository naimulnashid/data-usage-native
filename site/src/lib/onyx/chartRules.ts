/**
 * Arithmetic for the charts (rulebook: components, "Charts"). No framework
 * imports, so the same rules can be held on every platform and a page can
 * compute a card's callout on the server.
 */

/** One day of a daily series. `value` is null for a day nothing was recorded. */
export interface DayPoint {
  date: string;
  value: number | null;
}

const DAY_MS = 86_400_000;

function parseDay(iso: string): number {
  const [y, m, d] = iso.split('-').map(Number);
  return Date.UTC(y!, m! - 1, d!);
}

/**
 * Every calendar day from the first point to the last, with a missing day as
 * NULL, not zero.
 *
 * A line joins its points, so without the filled-in day a laptop left shut
 * for three days would be drawn as a smooth slope through them: usage
 * invented where there was no measurement. The chart draws a null at the
 * floor so the line stays one continuous line, and the null survives so the
 * tooltip can say "not recorded", which is a different thing from a quiet day.
 */
export function fillDays(points: readonly { date: string; value: number }[]): DayPoint[] {
  if (points.length === 0) return [];
  const byDate = new Map(points.map((p) => [p.date, p.value]));
  const sorted = [...byDate.keys()].sort();
  const out: DayPoint[] = [];
  for (let t = parseDay(sorted[0]!); t <= parseDay(sorted[sorted.length - 1]!); t += DAY_MS) {
    const date = new Date(t).toISOString().slice(0, 10);
    out.push({ date, value: byDate.get(date) ?? null });
  }
  return out;
}

/** The highest point, for the card's callout ("Heaviest day 14.2 GB · 19 Aug"). Null when nothing is above zero. */
export function peakOf<T extends { value: number | null }>(points: readonly T[]): (T & { value: number }) | null {
  let best: (T & { value: number }) | null = null;
  for (const p of points) {
    if (p.value !== null && p.value > 0 && (!best || p.value > best.value)) best = p as T & { value: number };
  }
  return best;
}

/** The mean of the RECORDED points: an unrecorded day is no evidence of a quiet one. */
export function meanOfRecorded(points: readonly { value: number | null }[]): number | null {
  const recorded = points.filter((p) => p.value !== null);
  if (recorded.length === 0) return null;
  return recorded.reduce((n, p) => n + p.value!, 0) / recorded.length;
}

/**
 * The value above which a point is marked "above trend": `factor` times the
 * mean of the recorded points. Null when there is nothing to compare with
 * (fewer than three recorded points, or a mean of zero).
 *
 * The factor is the product's, and it is measured, not guessed: pick it so
 * that about one day in twenty-five is marked. 2.5 where the quantity has no
 * ceiling (bytes), 1.5 where it has one (a day of screen time cannot pass 24
 * hours).
 */
export function aboveTrendThreshold(points: readonly { value: number | null }[], factor: number): number | null {
  const recorded = points.filter((p) => p.value !== null);
  if (recorded.length < 3) return null;
  const mean = meanOfRecorded(recorded)!;
  return mean > 0 ? mean * factor : null;
}

export function isAboveTrend(value: number | null, threshold: number | null): boolean {
  return value !== null && threshold !== null && value > threshold;
}

/**
 * The height of a horizontal bar chart: it grows with its bars, so a bar is
 * the same thickness whether there are four or fourteen, and never so short
 * that the axis has no room.
 */
export const BAR_ROW = 44;
export function rankChartHeight(bars: number, row: number = BAR_ROW, min: number = 220): number {
  return Math.max(min, bars * row + 40);
}

/** Largest first, as a ranking reads. Equal bars keep their incoming order. */
export function rankBars<T extends { value: number }>(bars: readonly T[]): T[] {
  return bars
    .map((bar, index) => ({ bar, index }))
    .sort((a, b) => b.bar.value - a.bar.value || a.index - b.index)
    .map((e) => e.bar);
}

/** A share of a total as a percentage, 0 when there is no total. */
export function shareOf(value: number, total: number): number {
  return total > 0 ? (value / total) * 100 : 0;
}

/** "12%", "3.4%", "<0.1%": one decimal only under 10%, where it carries information. */
export function formatShare(percent: number): string {
  if (percent <= 0) return '0%';
  if (percent < 0.1) return '<0.1%';
  return percent < 10 ? `${Math.round(percent * 10) / 10}%` : `${Math.round(percent)}%`;
}

/**
 * How many characters of a label fit a column of `width` pixels at the
 * small size, for the axis labels of a horizontal chart, which SVG cannot
 * truncate by itself. A label that does not fit is cut with an ellipsis and
 * keeps its full text as a tooltip.
 */
export function fitLabel(label: string, width: number, charWidth: number = 8.3): string {
  const max = Math.max(4, Math.floor(width / charWidth));
  return label.length <= max ? label : `${label.slice(0, max - 1).trimEnd()}…`;
}

// ------------------------------------------------------------ stacked days

/** Eight named bands, then "Others". Past that a stack is unreadable seams. */
export const STACK_TOP = 8;

/** One named thing and what it did on the days it did anything. */
export interface StackThing {
  id: string;
  name: string;
  /** The thing's own colour, the one it has in every other chart. */
  color?: string;
  points: readonly { date: string; value: number }[];
}

export interface StackSeries {
  /** The data key of the band: s0, s1, ... or "others". Never the id, which may hold a dot. */
  key: string;
  id: string;
  name: string;
  color?: string;
  total: number;
  /** True for the remainder, the only band that is not one thing. */
  remainder: boolean;
  /** How many things the band stands for: 1, or the remainder's count. */
  count: number;
}

export interface StackDay {
  date: string;
  /** False for a day inside the range on which nothing was recorded for anything. */
  recorded: boolean;
  total: number;
  /** One value per series key. An unrecorded day holds zeros so the bands stay continuous. */
  values: Record<string, number>;
}

/**
 * The bands of a stacked timeline: one per named thing over time.
 *
 * - Largest total first, which is the bottom of the stack, so the band that
 *   matters most sits on the axis where its height can be read.
 * - The top `top` things keep their names; the rest fold into "Others". At
 *   exactly top + 1 the remainder would stand for one thing, so all are shown
 *   (the donut's rule).
 * - A thing with nothing in the range is not a band.
 * - Every calendar day from the first to the last is present. A day with no
 *   point for any thing is "not recorded": drawn at zero, said in the tooltip.
 */
export function stackDays(
  things: readonly StackThing[], top: number = STACK_TOP, othersName: string = 'Others',
): { series: StackSeries[]; days: StackDay[] } {
  const ranked = rankBars(things
    .map((t) => ({ thing: t, value: t.points.reduce((n, p) => n + p.value, 0) }))
    .filter((t) => t.value > 0));
  if (ranked.length === 0) return { series: [], days: [] };

  const collapse = ranked.length > top + 1;
  const shown = collapse ? ranked.slice(0, top) : ranked;
  const rest = collapse ? ranked.slice(top) : [];

  const series: StackSeries[] = shown.map((r, i) => ({
    key: `s${i}`, id: r.thing.id, name: r.thing.name, color: r.thing.color, total: r.value, remainder: false, count: 1,
  }));
  if (rest.length) {
    series.push({
      key: 'others', id: '__others__', name: othersName, total: rest.reduce((n, r) => n + r.value, 0),
      remainder: true, count: rest.length,
    });
  }

  const byDate = new Map<string, Record<string, number>>();
  const add = (key: string, points: StackThing['points']) => {
    for (const p of points) {
      const row = byDate.get(p.date) ?? {};
      row[key] = (row[key] ?? 0) + p.value;
      byDate.set(p.date, row);
    }
  };
  shown.forEach((r, i) => add(`s${i}`, r.thing.points));
  rest.forEach((r) => add('others', r.thing.points));

  const dates = [...byDate.keys()].sort();
  const days: StackDay[] = [];
  for (let t = parseDay(dates[0]!); t <= parseDay(dates[dates.length - 1]!); t += DAY_MS) {
    const date = new Date(t).toISOString().slice(0, 10);
    const row = byDate.get(date);
    const values: Record<string, number> = {};
    let total = 0;
    for (const band of series) {
      const value = row?.[band.key] ?? 0;
      values[band.key] = value;
      total += value;
    }
    days.push({ date, recorded: row !== undefined, total, values });
  }
  return { series, days };
}

// ---------------------------------------------------------------- weekdays

const WEEKDAY_NAMES = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

/**
 * How many recorded days each weekday needs before the chart is drawn: one, so
 * the last seven days can be compared (owner, 2026-12-06; it was two, which
 * left a 7-day range blank).
 */
export const WEEKDAY_MIN_DAYS = 1;

/**
 * The weekday chart's height and widest bar. It takes a full row, so seven
 * bars would otherwise each fill a seventh of it: wide, squat blocks (owner,
 * 2026-12-05). Capped, they read as columns and the gaps between them grow.
 */
export const WEEKDAY_HEIGHT = 320;
export const WEEKDAY_BAR_MAX = 56;

export interface WeekdayColumn {
  /** 0 = Sunday ... 6 = Saturday, as Date.getUTCDay(). */
  weekday: number;
  /** "Sat": the axis label. */
  label: string;
  /** "Saturday": the tooltip's title. */
  name: string;
  /** Recorded days of this weekday in the range, quiet ones included. */
  days: number;
  total: number;
  /** total / days; null when the weekday has no recorded day. */
  average: number | null;
}

export interface WeekdaySummary {
  /** Seven columns, the first day of the week first. */
  columns: WeekdayColumn[];
  recordedDays: number;
  /** Every weekday has WEEKDAY_MIN_DAYS recorded days. Draw the chart only then. */
  enough: boolean;
  /** The highest average above zero; the first in week order on a tie. */
  busiest: WeekdayColumn | null;
  /** The lowest average among the weekdays that have one. */
  quietest: WeekdayColumn | null;
}

/**
 * The average day for each weekday, to show which day of the week carries
 * the most.
 *
 * An average, not a total: a 30-day range holds five of some weekdays and
 * four of the others, and a total would make those days look a quarter
 * heavier for no reason but the calendar.
 *
 * The divisor is the RECORDED days of that weekday. A quiet day that was
 * recorded counts (it is a real zero); a day nothing was recorded does not,
 * as for "above trend". Pass the range through fillDays() or give nulls for
 * unrecorded days; a date absent from `points` is simply not counted.
 *
 * `weekStart` is 0 = Sunday ... 6 = Saturday; the house default is Saturday.
 */
export function weekdayAverages(
  points: readonly { date: string; value: number | null }[], weekStart: number = 6,
): WeekdaySummary {
  const totals = [0, 0, 0, 0, 0, 0, 0];
  const counts = [0, 0, 0, 0, 0, 0, 0];
  let recordedDays = 0;
  for (const p of points) {
    if (p.value === null) continue;
    const day = new Date(parseDay(p.date)).getUTCDay();
    totals[day]! += p.value;
    counts[day]! += 1;
    recordedDays += 1;
  }
  const columns: WeekdayColumn[] = Array.from({ length: 7 }, (_, i) => {
    const weekday = (weekStart + i) % 7;
    const name = WEEKDAY_NAMES[weekday]!;
    const days = counts[weekday]!;
    return { weekday, label: name.slice(0, 3), name, days, total: totals[weekday]!, average: days > 0 ? totals[weekday]! / days : null };
  });
  let busiest: WeekdayColumn | null = null;
  let quietest: WeekdayColumn | null = null;
  for (const c of columns) {
    if (c.average === null) continue;
    if (c.average > 0 && (!busiest || c.average > busiest.average!)) busiest = c;
    if (!quietest || c.average < quietest.average!) quietest = c;
  }
  return { columns, recordedDays, enough: columns.every((c) => c.days >= WEEKDAY_MIN_DAYS), busiest, quietest };
}

/** "9 Mondays", "1 Monday": what a column's average rests on. */
export function weekdayCount(column: Pick<WeekdayColumn, 'days' | 'name'>): string {
  return `${column.days} ${column.name}${column.days === 1 ? '' : 's'}`;
}

// ------------------------------------------------------------- time of day

/** Hours per block: six blocks, so the chart fits half a row beside the weekday chart. */
export const TIME_BLOCK_HOURS = 4;

/** How many recorded days the time-of-day chart needs: with fewer, one odd day decides it. */
export const TIME_OF_DAY_MIN_DAYS = 7;

/** One day's value in each of its 24 local hours; null for a day nothing was recorded. */
export interface HourDay {
  date: string;
  hours: readonly number[] | null;
}

export interface TimeBlock {
  /** The first hour, 0, 4, ... 20. */
  from: number;
  /** "08": the axis label, the block's first hour, as the hour-of-day chart labels its hours. A range ("08–12") collides at half width. */
  label: string;
  /** "08:00 to 12:00": the tooltip's title. */
  title: string;
  total: number;
  /** total / recorded days; null when no day is recorded. */
  average: number | null;
}

export interface TimeOfDaySummary {
  blocks: TimeBlock[];
  recordedDays: number;
  /** TIME_OF_DAY_MIN_DAYS recorded days. Draw the chart only then. */
  enough: boolean;
  /** The highest average above zero; the earlier block on a tie. */
  busiest: TimeBlock | null;
  quietest: TimeBlock | null;
}

const hh = (h: number) => String(h % 24).padStart(2, '0');

/**
 * The average day split into blocks of TIME_BLOCK_HOURS: which part of the
 * day carries the most. The weekday chart's partner, by the same rule: every
 * block is divided by the RECORDED days in the range, a quiet day counting
 * and an unrecorded one (hours null) not, so the six averages add up to the
 * average day.
 */
export function timeOfDayAverages(days: readonly HourDay[]): TimeOfDaySummary {
  const count = 24 / TIME_BLOCK_HOURS;
  const totals = Array.from({ length: count }, () => 0);
  let recordedDays = 0;
  for (const d of days) {
    if (d.hours === null) continue;
    recordedDays += 1;
    d.hours.forEach((v, h) => { if (h < 24) totals[Math.floor(h / TIME_BLOCK_HOURS)]! += v; });
  }
  const blocks: TimeBlock[] = totals.map((total, i) => {
    const from = i * TIME_BLOCK_HOURS;
    const to = from + TIME_BLOCK_HOURS;
    return {
      from, total,
      label: hh(from),
      title: `${hh(from)}:00 to ${hh(to)}:00`,
      average: recordedDays > 0 ? total / recordedDays : null,
    };
  });
  let busiest: TimeBlock | null = null;
  let quietest: TimeBlock | null = null;
  for (const b of blocks) {
    if (b.average === null) continue;
    if (b.average > 0 && (!busiest || b.average > busiest.average!)) busiest = b;
    if (!quietest || b.average < quietest.average!) quietest = b;
  }
  return { blocks, recordedDays, enough: recordedDays >= TIME_OF_DAY_MIN_DAYS, busiest, quietest };
}

// ------------------------------------------------------------------ months

/** How many months the month chart shows: a year, so a season repeats once. */
export const MONTHS_SHOWN = 12;

/** How many months must have a recorded day before the month chart is drawn: one bar is not a chart. */
export const MONTH_MIN = 2;

const MONTH_NAMES_LONG = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

export interface MonthColumn {
  /** "2026-11". */
  month: string;
  /** "Nov": the axis label. */
  label: string;
  /** "November 2026": the tooltip's title. */
  title: string;
  /** Recorded days of the month, quiet ones included. */
  days: number;
  total: number;
  /** total / days; null for a month with no recorded day. */
  average: number | null;
}

export interface MonthSummary {
  columns: MonthColumn[];
  /** MONTH_MIN months have a recorded day. Draw the chart only then. */
  enough: boolean;
  busiest: MonthColumn | null;
  quietest: MonthColumn | null;
}

/**
 * The average day of each of the last `months` calendar months, ending with
 * the month of the last point: whether usage is drifting over the year.
 *
 * An average per recorded day, never a month's total: the current month is
 * always partial, and a total would draw it as a collapse. The total is still
 * carried for the tooltip, where a monthly bill reads it. A month with no
 * recorded day has no average and draws nothing; a recorded quiet day counts.
 */
export function monthAverages(
  points: readonly { date: string; value: number | null }[], months: number = MONTHS_SHOWN,
): MonthSummary {
  const totals = new Map<string, { total: number; days: number }>();
  let last = '';
  for (const p of points) {
    const month = p.date.slice(0, 7);
    if (month > last) last = month;
    if (p.value === null) continue;
    const m = totals.get(month) ?? { total: 0, days: 0 };
    m.total += p.value;
    m.days += 1;
    totals.set(month, m);
  }
  if (!last) return { columns: [], enough: false, busiest: null, quietest: null };
  let [y, mo] = last.split('-').map(Number) as [number, number];
  const keys: string[] = [];
  for (let i = 0; i < months; i++) {
    keys.unshift(`${y}-${String(mo).padStart(2, '0')}`);
    mo -= 1;
    if (mo === 0) { mo = 12; y -= 1; }
  }
  const columns = keys.map((month) => {
    const m = totals.get(month);
    const name = MONTH_NAMES_LONG[Number(month.slice(5)) - 1]!;
    return {
      month, label: name.slice(0, 3), title: `${name} ${month.slice(0, 4)}`,
      days: m?.days ?? 0, total: m?.total ?? 0, average: m && m.days > 0 ? m.total / m.days : null,
    };
  });
  let busiest: MonthColumn | null = null;
  let quietest: MonthColumn | null = null;
  for (const c of columns) {
    if (c.average === null) continue;
    if (c.average > 0 && (!busiest || c.average > busiest.average!)) busiest = c;
    if (!quietest || c.average < quietest.average!) quietest = c;
  }
  return { columns, enough: columns.filter((c) => c.days > 0).length >= MONTH_MIN, busiest, quietest };
}
