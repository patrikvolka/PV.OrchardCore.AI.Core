/**
 * Stránka Spotřeba: skládaný sloupcový graf tokenů v čase a pole vlastního období ve filtru.
 * Data jsou v prvku <script type="application/json" id="ai-usage-data">. Bez skriptu zůstávají tabulky.
 */
(() => {
    'use strict';

    const SVG = 'http://www.w3.org/2000/svg';
    const HEIGHT = 260, TOP = 10, BOTTOM = 26, MAX_BAR = 24, GAP = 2, RADIUS = 4;

    const svgNode = (name, attributes, parent) => {
        const node = document.createElementNS(SVG, name);
        for (const [key, value] of Object.entries(attributes)) node.setAttribute(key, value);
        parent?.append(node);
        return node;
    };

    /** Nejbližší „hezký“ krok osy (1, 2, 5 × 10^n), vždy celé číslo. */
    const niceStep = (max, count) => {
        const raw = Math.max(1, max / count);
        const power = 10 ** Math.floor(Math.log10(raw));
        return [1, 2, 5, 10].map(m => m * power).find(s => s >= raw);
    };

    /** Sloupec se zaoblením jen nahoře. */
    const columnPath = (x, y, width, height, rounded) => {
        const r = rounded ? Math.min(RADIUS, height, width / 2) : 0;
        return `M${x},${y + height}V${y + r}Q${x},${y} ${x + r},${y}H${x + width - r}Q${x + width},${y} ${x + width},${y + r}V${y + height}Z`;
    };

    const initChart = () => {
        const host = document.getElementById('ai-usage-chart');
        const source = document.getElementById('ai-usage-data');
        if (!host || !source) return;

        const { periods, series } = JSON.parse(source.textContent);
        const locale = host.dataset.locale || undefined;
        const byMonth = periods[0].length === 7;
        const full = new Intl.NumberFormat(locale);
        const compact = new Intl.NumberFormat(locale, { notation: 'compact', maximumFractionDigits: 1 });
        const date = key => new Date(`${byMonth ? `${key}-01` : key}T00:00:00Z`);
        const shortDate = new Intl.DateTimeFormat(locale, { timeZone: 'UTC', ...(byMonth ? { month: 'numeric', year: 'numeric' } : { day: 'numeric', month: 'numeric' }) });
        const longDate = new Intl.DateTimeFormat(locale, { timeZone: 'UTC', ...(byMonth ? { month: 'long', year: 'numeric' } : { dateStyle: 'full' }) });
        const totals = periods.map((_, i) => series.reduce((sum, s) => sum + s.values[i], 0));
        const max = Math.max(...totals);
        const step = niceStep(max, 4);
        const top = Math.max(step, Math.ceil(max / step) * step);

        const tooltip = document.createElement('div');
        tooltip.className = 'ai-usage-tooltip';
        tooltip.setAttribute('role', 'status');
        tooltip.hidden = true;

        let svg, bands = [], centers = [], active = -1;

        const show = index => {
            bands[active]?.classList.remove('active');
            active = index;
            if (index < 0) { tooltip.hidden = true; return; }
            bands[index].classList.add('active');

            const row = (value, name, slot) => {
                const line = document.createElement('div');
                if (slot !== undefined) {
                    const key = document.createElement('span');
                    key.className = `key ai-usage-s${slot}`;
                    line.append(key);
                }
                const strong = document.createElement('strong');
                strong.textContent = full.format(value);
                const label = document.createElement('span');
                label.className = 'name';
                label.textContent = name;
                line.append(strong, label);
                return line;
            };

            const title = document.createElement('div');
            title.textContent = longDate.format(date(periods[index]));
            // Pořadí shora dolů odpovídá sloupci.
            const rows = series.filter(s => s.values[index] > 0).reverse().map(s => row(s.values[index], s.name, s.slot));
            if (rows.length !== 1) rows.push(row(totals[index], host.dataset.total));
            tooltip.replaceChildren(title, ...rows);
            tooltip.hidden = false;

            const left = centers[index] + 16;
            const fits = left + tooltip.offsetWidth <= host.clientWidth;
            tooltip.style.left = `${Math.max(0, fits ? left : centers[index] - 16 - tooltip.offsetWidth)}px`;
        };

        const render = () => {
            const width = host.clientWidth;
            if (!width) return;
            const focused = document.activeElement === svg;
            const previous = active;

            const next = svgNode('svg', { viewBox: `0 0 ${width} ${HEIGHT}`, role: 'img', tabindex: 0, 'aria-label': host.dataset.label });
            svg?.remove();
            svg = next;
            host.prepend(svg);

            const ticks = Array.from({ length: Math.round(top / step) + 1 }, (_, i) => i * step);
            const format = top >= 10000 ? compact : full;
            const plotHeight = HEIGHT - TOP - BOTTOM;
            const y = value => TOP + plotHeight * (1 - value / top);

            const labels = ticks.map(tick => {
                const text = svgNode('text', { y: y(tick) + 4, 'text-anchor': 'end' }, svg);
                text.textContent = format.format(tick);
                return text;
            });
            const left = Math.ceil(Math.max(...labels.map(l => l.getComputedTextLength()))) + 8;
            labels.forEach(l => l.setAttribute('x', left - 8));
            ticks.forEach(tick => svgNode('line', { class: tick ? 'grid' : 'axis', x1: left, x2: width, y1: y(tick), y2: y(tick) }, svg));

            const slot = (width - left) / periods.length;
            const bar = Math.max(1, Math.min(MAX_BAR, slot - GAP));
            centers = periods.map((_, i) => left + slot * (i + .5));
            bands = periods.map((_, i) => svgNode('rect', { class: 'band', x: left + slot * i, y: TOP, width: slot, height: plotHeight }, svg));

            periods.forEach((_, i) => {
                const visible = series.filter(s => s.values[i] > 0);
                let sum = 0;
                visible.forEach((s, n) => {
                    const last = n === visible.length - 1;
                    const bottom = y(sum) - (n ? GAP : 0);
                    sum += s.values[i];
                    const height = Math.max(last && !n ? 1 : 0, bottom - y(sum));
                    if (height > 0) svgNode('path', { class: `mark ai-usage-s${s.slot}`, d: columnPath(centers[i] - bar / 2, bottom - height, bar, height, last), 'pointer-events': 'none' }, svg);
                });
            });

            // Popisky dnů tak řídké, aby se nepřekrývaly; počítá se od nejnovějšího.
            const every = Math.max(1, Math.ceil((byMonth ? 64 : 48) / slot));
            periods.forEach((key, i) => {
                if ((periods.length - 1 - i) % every) return;
                const text = svgNode('text', { x: centers[i], y: HEIGHT - 6, 'text-anchor': 'middle' }, svg);
                text.textContent = shortDate.format(date(key));
                const half = text.getComputedTextLength() / 2;
                text.setAttribute('x', Math.min(width - half, Math.max(left + half, centers[i])));
            });

            svg.addEventListener('pointermove', event => {
                const x = event.clientX - svg.getBoundingClientRect().left;
                const index = Math.floor((x - left) / slot);
                const inside = index >= 0 && index < periods.length;
                if (!inside) show(-1); else if (index !== active) show(index);
            });
            svg.addEventListener('pointerleave', () => show(-1));
            svg.addEventListener('focus', () => { if (active < 0 && svg.matches(':focus-visible')) show(periods.length - 1); });
            svg.addEventListener('blur', () => show(-1));
            svg.addEventListener('keydown', event => {
                const target = { ArrowLeft: active - 1, ArrowRight: active + 1, Home: 0, End: periods.length - 1 }[event.key];
                if (event.key === 'Escape') { show(-1); return; }
                if (target === undefined) return;
                event.preventDefault();
                show(Math.min(periods.length - 1, Math.max(0, target)));
            });

            active = -1;
            if (focused) svg.focus();
            show(focused ? previous : -1);
        };

        host.append(tooltip);
        let lastWidth = 0;
        new ResizeObserver(() => {
            if (host.clientWidth === lastWidth) return;
            lastWidth = host.clientWidth;
            render();
        }).observe(host);
    };

    const initFilter = () => {
        const days = document.getElementById('ai-usage-days');
        if (!days) return;
        const custom = document.querySelectorAll('.ai-usage-custom');
        const update = () => custom.forEach(field => {
            const hidden = days.value !== '0';
            field.hidden = hidden;
            field.querySelector('input').disabled = hidden;
        });
        days.addEventListener('change', update);
        update();
    };

    const init = () => { initFilter(); initChart(); };
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init); else init();
})();
