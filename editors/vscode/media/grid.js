// The grid: a CSV file on its own, or the tables of a book with what the book calculates, in one
// page. Only the rows in view are in the page: they are asked for as the grid scrolls, so a table
// of a million rows scrolls like one of a hundred. Nothing is typed into a cell: a double click
// (or Enter) shows the cell in the editor. A block is selected with the mouse or Shift and the
// arrows, then copied, cut, emptied, or pasted over from the clipboard.
//
// For a book, the top of the page says how its checks came out, and each table is a tab, as the
// sheets of a spreadsheet are. Calculated columns are tinted; resting on one of their cells shows
// how it came out.
(function () {
    const vscode = acquireVsCodeApi();
    const view = document.getElementById('view');
    const head = document.getElementById('head');
    const body = document.getElementById('body');
    const pane = document.getElementById('pane');   // what the rows are drawn in: it stays in the window (see topOf)
    const room = document.getElementById('room');   // as high as all the rows: the length of the scroll
    const foot = document.getElementById('foot');
    const summary = document.getElementById('summary');
    const tabs = document.getElementById('tabs');
    // The tabs in a row with, at their left, the button for the list of them all (see showTabs): only the tabs scroll.
    // What stands before and after the tabs stands before and after this row.
    const tabsBar = document.createElement('div');
    tabsBar.className = 'tabs-bar';
    tabs.before(tabsBar);
    tabsBar.append(tabs);
    const tip = document.getElementById('tip');
    const sizeText = document.getElementById('size');
    const selectionText = document.getElementById('selection');
    const messageText = document.getElementById('message');
    // Beside the size: how the file is written (its encoding, and what stands between its fields).
    const formatText = document.createElement('span');
    sizeText.after(formatText);
    // Under the columns' names: a box for each column, to show only the rows that hold what is typed there.
    const filterBar = el0('div', 'filters');
    filterBar.hidden = true;
    head.after(filterBar);
    // Over a CSV file's grid: what can be done with the file as a whole.
    const topBar = el0('div', 'bar');
    topBar.hidden = true;
    document.getElementById('stage').before(topBar);
    // Over the grid, one line of what it is: a file as it is, or a table of a book (rows from where, what the book
    // calculates). The two look alike: this tells them apart.
    const where = el0('div', 'where');
    where.hidden = true;
    document.getElementById('stage').before(where);
    let whereFile = null;                // of a file's grid: { books: [names of the books that read it], readOnly }
    // Over a pivot of a book: what it is made of (the columns down, the one across, what is calculated), each to be
    // chosen anew. What is chosen is written into the pivot's lines of the book: the book stays what says it.
    const fieldsBar = el0('div', 'fields');
    fieldsBar.hidden = true;
    document.getElementById('stage').before(fieldsBar);

    let fieldsShown = '';
    function drawFields(f) {
        fieldsBar.hidden = !f;
        // The same as is shown: left as it is (the book is calculated again for every letter typed in it, and a list may be open).
        const same = JSON.stringify([table, f]);
        if (f && same === fieldsShown && fieldsBar.children.length > 0) return;
        fieldsShown = same;
        fieldsBar.replaceChildren();
        if (!f) return;
        const rows = f.rows.slice();
        // (The server leaves a null out of what it answers: none across, a formula that is more than one function of one
        // column, the rows counted. Each is sent as null, as the extension takes it: an undefined was no message at all,
        // and a pivot without `across` was never written, whatever was chosen.)
        let cols = f.cols ?? null, fn = f.function ?? null, column = f.column ?? null;
        const apply = () => vscode.postMessage({ type: 'pivotSet', table, rows, cols, fn, column });
        // A list to choose one of: `options` are [value, text] pairs.
        const pick = (options, value, chosen, title) => {
            const select = document.createElement('select');
            for (const [v, text] of options) {
                const option = document.createElement('option');
                option.value = v;
                option.textContent = text;
                select.append(option);
            }
            select.value = value ?? '';
            if (title) select.title = title;
            select.addEventListener('change', () => chosen(select.value));
            return select;
        };
        // (The mark before a label is the color of what it chooses in the grid: the columns down, the columns across.)
        const group = (label, mark) => {
            const box = el('span', 'group');
            box.append(el('span', 'label' + (mark ? ' ' + mark : ''), label));
            fieldsBar.append(box);
            return box;
        };
        const names = f.columns.map(c => c.name);

        // Down the rows: each column, to be changed for another or taken away, and one more to add.
        const down = group(say('fieldRows'), 'rows');
        rows.forEach((name, i) => {
            const others = names.filter(n => n === name || (!rows.includes(n) && n !== cols));
            const options = others.map(n => [n, n]);
            if (rows.length > 1) options.push(['', say('fieldRemove')]);
            down.append(pick(options, name, v => { if (v) rows[i] = v; else rows.splice(i, 1); apply(); }));
        });
        const free = names.filter(n => !rows.includes(n) && n !== cols);
        if (free.length > 0) down.append(pick([['', say('fieldAdd')]].concat(free.map(n => [n, n])), '', v => { if (v) { rows.push(v); apply(); } }));

        // Across: one column, or none.
        const across = group(say('fieldCols'), 'cols');
        across.append(pick([['', say('fieldNone')]].concat(names.filter(n => !rows.includes(n)).map(n => [n, n])), cols || '', v => { cols = v || null; apply(); }));

        // What is calculated: a function of a column of numbers. A formula that is more than that is the book's to change.
        // A pivot of several columns of its own (`col lines = count()`, `col longest = max(took)`) has no one value: their
        // names, to be changed in the book.
        const value = group(say('fieldValue'));
        if (!fn) {
            const formula = el('span', 'formula', f.own ? f.own.join(', ') : f.formula || '—');
            formula.title = say(f.own ? 'fieldOwn' : 'fieldFormula');
            value.append(formula);
            return;
        }
        const numbers = f.columns.filter(c => c.number).map(c => c.name);
        // How many there are is asked of any column; everything else of a column of numbers.
        value.append(pick(f.functions.map(name => [name, say('fn_' + name)]), fn, v => {
            fn = v;
            if (fn !== 'count' && !numbers.includes(column)) column = numbers[0] || null;
            if (!column) column = names[0] || null;
            if (fn !== 'count' && !numbers.includes(column)) return;
            apply();
        }));
        const choice = fn === 'count' ? names : numbers;
        // Counted, the rows themselves (`count()`) come first: without them a pivot that counts its rows showed an empty list.
        const options = (column && !choice.includes(column) ? [column] : []).concat(choice).map(n => [n, n]);
        if (fn === 'count') options.unshift(['', say('fieldAllRows')]);
        value.append(pick(options, column, v => { column = v || null; apply(); }));
    }

    // At the top right: a box to look for a text in every cell.
    const findBar = el0('div', 'find');
    findBar.hidden = true;
    document.body.append(findBar);

    function el0(tag, id) {
        const node = document.createElement(tag);
        node.id = id;
        return node;
    }

    const ROW = 24;          // the height of a row, in pixels
    const PAGE = 200;        // rows are fetched in pages of this many
    const MARK_MARGIN = 3;   // the rows seen beside a marked row gone to (Alt+↑, Alt+↓)
    // A browser stops laying out at about 33 million device pixels, fewer CSS pixels on a scaled
    // display (at 150 % the grid stopped at row 932,000). Past this height the rows are spread over it.
    const MAX_HEIGHT = 8_000_000;

    let words = {};
    let book = null;                  // the calculated book, when the page shows one
    let table = null;                 // the name of the table shown, for a book
    // How much wider the numbers are for the names of the bookmarks by them (`mark NAME = ROW`): as wide as the longest
    // shown, up to about ten wide letters. And the row the status bar last said the marks of (see paint).
    const NAME_ROOM = 164;
    let nameRoom = 0, toldRow = -1;
    // What is shown: its size, and for each column its name, width, and what it is.
    let rows = 0, columns = 0, header = [], widths = [], numbers = [], kinds = [], types = [], lines = [], formulas = [], totals = null, totalLines = [];
    let gutter = 48;
    const cache = new Map();          // row -> { line, cells, errors, state }
    const asked = new Set();          // pages asked for since what is shown last changed
    let selection = null;             // { r0, c0, r1, c1 }: from the anchor to the active cell
    let cursorRow = -1;               // the row the editor's cursor is on
    // The row under the last, typed into: its first cell typed adds it. It is a row of the table here at once (with the
    // row under it to type the next into), and what is typed into it before the file or the book has it waits (sent at
    // once, it would add the row again). { row, waiting: [{ column, value }] }
    let adding = null;
    let told = 0;                     // the rows the table has, as the file or the book last said
    let tabbed = null;                // the active cell, reached by Tab from a column: { r, c, from }

    // ---- the rows behind a row of a pivot ----
    //
    // A row of a pivot can be opened: under it come the rows of the source it is made of, with the source's own
    // columns (a line of their names, the rows, and a line that says how many are left out). The page then has
    // more rows than the table: `rows` counts them all, and a row of the page is found in the table by placeBox().
    const opened = new Map();         // by the pivot's row: { source, header, right, widths, total, rows: [{ row, line, cells }] }
    let tableRows = 0;                // the rows of the table itself
    let canOpen = false;              // the table shown is a pivot
    const INSET = 28;                 // how far the rows under a row stand in from the row numbers
    const linesOf = d => 1 + d.rows.length + (d.total > d.rows.length ? 1 : 0);
    const lettersOf = text => [...String(text)].reduce((n, letter) => n + (letter.charCodeAt(0) > 0xFF ? 2 : 1), 0);
    // (A name over the rows under an opened row has the ▼ of its filter beside it: room for three letters more.)
    const nameLetters = name => lettersOf(name) + 3;

    // ---- a pivot's outline ----
    //
    // A pivot of two or more `rows` columns has a row for every combination of their values, the first column's
    // outermost. It is laid out as an outline: over the rows of one value of an outer column stands a row for
    // that value, with what the pivot comes to for all of them, and the rows under it can be hidden.
    let levels = null;                // how many values each `rows` column has, for such a pivot
    let hollow = null;                // its rows that no row of the source stands behind
    const closed = new Set();         // the rows standing over others whose rows are hidden: 'level:place'
    const over = new Map();           // by level: the rows standing over others that are known, and the pages asked for
    const overOf = level => over.get(level) || over.set(level, { cache: new Map(), asked: new Set() }).get(level);

    // What each row of the page is, when the page's rows are not just the table's (null then): the table's row
    // (or the first under it), what it is (-1 the row itself, -2 a row standing over others, else a line under an
    // opened row), and for a row standing over others its level and its place among those of the level.
    let vis = null;
    let whereOf = null;               // where each row of the table is on the page (when hidden: the row that hides it)

    function rebuild() {
        if (!levels && opened.size === 0) { vis = whereOf = null; rows = tableRows + (grows() ? 1 : 0); return; }
        if (!levels) hollow = null;
        const g = [], d = [], l = [], p = [];
        whereOf = new Int32Array(tableRows);
        const keys = levels ? levels.length : 1;
        // How many rows up to each have rows of the source behind them: a combination the source has no row for is
        // a row of the pivot all the same (of zeros), and in an outline it is left out, with the rows over nothing.
        const have = new Int32Array(tableRows + 1);
        for (let r = 0; r < tableRows; r++) have[r + 1] = have[r] + (hollow && hollow.has(r) ? 0 : 1);
        const walk = (level, index, start, count) => {
            if (level === keys - 1) {
                for (let r = start; r < start + count; r++) {
                    if (have[r + 1] === have[r]) { whereOf[r] = Math.max(g.length - 1, 0); continue; }
                    whereOf[r] = g.length;
                    g.push(r); d.push(-1); l.push(0); p.push(0);
                    const detail = opened.get(r);
                    if (detail) for (let k = 0, n = linesOf(detail); k < n; k++) { g.push(r); d.push(k); l.push(0); p.push(0); }
                }
                return;
            }
            const size = levels[level], each = count / size;
            for (let i = 0; i < size; i++) {
                const place = index * size + i, first = start + i * each, at = g.length;
                if (have[first + each] === have[first]) { whereOf.fill(Math.max(at - 1, 0), first, first + each); continue; }
                g.push(first); d.push(-2); l.push(level + 1); p.push(place);
                if (closed.has((level + 1) + ':' + place)) whereOf.fill(at, first, first + each);
                else walk(level + 1, place, first, each);
            }
        };
        walk(0, 0, 0, tableRows);
        vis = { g, d, l, p };
        rows = g.length;
    }

    // A row of the page: the table's row g itself (d: -1), a row standing over others (d: -2; g is the first under
    // it), or line d under an opened row (0: the names of the source's columns).
    function place(shown) {
        if (!vis || shown < 0 || shown >= vis.g.length) return { g: shown, d: -1 };
        return { g: vis.g[shown], d: vis.d[shown], level: vis.l[shown], p: vis.p[shown] };
    }

    // Where a row of the table is on the page.
    function shownOf(row) {
        return whereOf && row < whereOf.length ? whereOf[row] : row;
    }

    // Where a row of the table to be gone to is on the page: the rows it stands under, when closed, are opened for it.
    function seenAt(row) {
        for (let at = place(shownOf(row)); at.d === -2 && closed.delete(at.level + ':' + at.p); at = place(shownOf(row))) reshow();
        return shownOf(row);
    }

    // A row that stands over others, when it is known; asked for when it is not.
    function nodeOf(level, at) {
        const known = overOf(level), page = Math.floor(at / PAGE);
        if (!known.cache.has(at) && !known.asked.has(page)) {
            known.asked.add(page);
            vscode.postMessage({ type: 'rows', table, level, from: page * PAGE, count: PAGE });
        }
        return known.cache.get(at);
    }

    function toggle(g) {
        if (!opened.has(g)) { askDetail(g); return; }
        opened.delete(g);
        reshow();
    }

    function toggleNode(node) {
        if (!closed.delete(node)) closed.add(node);
        reshow();
    }

    // The rows of the page have changed: the selection was of rows that have moved. (A row under an opened row that has
    // the focus keeps it while it is there: the rows under it are asked for again when the book is calculated again, a
    // row marked from here among them.)
    function reshow() {
        rebuild();
        selection = null;
        if (detailAt && !sourceOf(detailAt)) detailAt = null;
        resize();
        draw();
    }

    // ---- the rows under an opened row of a pivot ----

    // The row of the source under an opened row that has the focus: the pivot's row (g) and the line under it (d, from 1;
    // 0 is the names). Null: none has it. It is not the selection: those rows have the source's columns, not the pivot's.
    let detailAt = null;

    // The row of the source a line under an opened row shows (null: the names, the line that says there are more, or none).
    function sourceOf(at) {
        const d = at && opened.get(at.g);
        return d && at.d >= 1 && at.d <= d.rows.length ? d.rows[at.d - 1] : null;
    }

    // Where on the page a line under an opened row is (-1: not on it, as under a group that is closed).
    function detailPageRow(at) {
        if (!at || !vis || !opened.has(at.g)) return -1;
        const top = shownOf(at.g), there = place(top);
        return there.g === at.g && there.d === -1 ? top + 1 + at.d : -1;
    }

    // A line under an opened row given the focus (the selection of the pivot's cells goes): it is marked, and seen.
    function focusDetail(at) {
        if (!sourceOf(at)) return;
        selection = null;
        detailAt = { g: at.g, d: at.d };
        paint();
        const r = detailPageRow(detailAt);
        if (r >= 0) bringIntoView(r, -1);
    }

    // The first or the last row under the opened row the focus is in, or the selected row has open; else under the
    // nearest opened row before the selection (Alt+Home, Alt+End).
    function detailEnd(first) {
        let g = detailAt ? detailAt.g : -1;
        if (g < 0) {
            const from = selection ? place(selection.r1).g : 0;
            const keys = [...opened.keys()].sort((a, b) => a - b);
            g = opened.has(from) ? from : keys.filter(k => k <= from).pop() ?? keys[0] ?? -1;
        }
        const d = opened.get(g);
        if (!d || d.rows.length === 0) return false;
        focusDetail({ g, d: first ? 1 : d.rows.length });
        return true;
    }

    // The keys on a line under an opened row: up and down along those lines, and on out of them at either end to the rows
    // of the pivot; Escape back to the opened row; Enter where the row is written.
    function detailKey(e) {
        const d = opened.get(detailAt.g), here = detailPageRow(detailAt);
        if (!d || here < 0) { detailAt = null; return false; }
        const n = d.rows.length, over = here - detailAt.d - 1;
        const toPivot = r => { if (r < 0 || r >= rows) return; detailAt = null; select(r, 0, r, 0); bringIntoView(r, -1); };
        const page = Math.max(Math.floor(view.clientHeight / ROW) - 2, 1);
        switch (e.key) {
            case 'ArrowUp': if (detailAt.d > 1) focusDetail({ g: detailAt.g, d: detailAt.d - 1 }); else toPivot(over); return true;
            // (After the last row: the line that says there are more, if there are, and then the next row of the pivot.)
            case 'ArrowDown': if (detailAt.d < n) focusDetail({ g: detailAt.g, d: detailAt.d + 1 }); else toPivot(here + (d.total > n ? 2 : 1)); return true;
            case 'PageUp': focusDetail({ g: detailAt.g, d: Math.max(1, detailAt.d - page) }); return true;
            case 'PageDown': focusDetail({ g: detailAt.g, d: Math.min(n, detailAt.d + page) }); return true;
            case 'Escape': toPivot(over); return true;
            case 'Enter': case 'F2': {
                const source = sourceOf(detailAt);
                if (source) vscode.postMessage({ type: 'jump', table: d.source, row: source.row, column: d.columns ? d.columns[0] : 0 });
                return true;
            }
        }
        return false;
    }

    function detailRow(r, at) {
        const d = opened.get(at.g);
        const row = el('div', 'row detail' + (at.d === 0 ? ' names' : ''));
        row.style.top = topOf(r) + 'px';
        row.dataset.r = r;
        row.dataset.g = at.g;
        const source = at.d >= 1 && at.d <= d.rows.length ? d.rows[at.d - 1] : null;
        const number = el('div', 'num-cell', source ? String(source.number ?? source.line) : '');
        if (source && source.place) number.title = source.place;
        // (A row of the source that its table marks: marked here too, as it is in the source's own tab.)
        if (source && source.mark) markLook(row, number, source, source.place);
        number.style.width = gutter + 'px';
        row.append(number);
        const inset = el('div', 'inset');
        const part = (text, c) => {
            const node = el('div', 'part' + (d.right[c] ? ' num' : ''), String(text).replace(/\r?\n/g, '⏎'));
            node.style.width = d.widths[c] + 'px';
            return node;
        };
        // (The names take a grip at their right, as the grid's do: the rows under every opened row of the pivot follow.)
        // And the ▼ of a filter, as the grid's names have it: the rows under every opened row of the pivot are filtered.
        if (at.d === 0) d.header.forEach((name, c) => {
            const node = part(name, c);
            node.classList.add('has-drop');
            const look = detailLook(), order = look.sorted && look.sorted.column === c;
            const drop = el('div', 'drop' + ((look.texts[c] || '').trim() || look.values[c] || order ? ' on' : ''), order ? (look.sorted.descending ? '↓' : '↑') : '▼');
            drop.addEventListener('mousedown', e => {
                e.preventDefault();
                e.stopPropagation();
                if (!menu.hidden && menuFor && menuFor.g === at.g && menuColumn === c) closeMenu(); else openMenu(c, node, detailMenu(at.g));
            });
            drop.addEventListener('dblclick', e => e.stopPropagation());
            node.append(drop, detailGrip(at.g, c));
            inset.append(node);
        });
        else if (source) source.cells.forEach((text, c) => {
            const node = part(text, c);
            node.dataset.source = source.row;
            // (Which of the columns its table shows: the columns the pivot's rows are made of are left out here.)
            node.dataset.sc = d.columns ? d.columns[c] : c;
            node.dataset.table = d.source;
            inset.append(node);
        });
        else inset.append(el('div', 'more', say('moreRows', (d.total - d.rows.length).toLocaleString())));
        row.append(inset);
        return row;
    }

    // How the reader filtered and sorted the rows under the opened rows of a pivot, by the pivot: as a table's, by the ▼
    // at each name over them. Every opened row of the pivot is filtered alike (its rows have the same columns, as they
    // have the same widths), and a row opened after it is too. The page keeps it while it is open, and sends it each
    // time the rows are asked for: the server filters every row behind the row, not only those it sends.
    // (`good`: as the server last took it. A condition it cannot read is put back to that.)
    const detailLooks = new Map();
    function detailLook(name = table) {
        if (!detailLooks.has(name)) detailLooks.set(name, { texts: [], values: [], sorted: null, good: null });
        return detailLooks.get(name);
    }
    function lookFilters(look) {
        const filters = [];
        for (let column = 0; column < Math.max(look.texts.length, look.values.length); column++) {
            const text = look.texts[column] || '', values = look.values[column];
            if (text.trim() || values) filters.push({ column, text, values });
        }
        return filters;
    }
    function askDetail(g, name = table) {
        const look = detailLook(name);
        vscode.postMessage({ type: 'detail', table: name, row: g, filters: lookFilters(look), sort: look.sorted ? look.sorted.column : null, descending: !!(look.sorted && look.sorted.descending) });
    }
    // The menu of a column under an opened row (see openMenu): it filters and sorts the rows under every opened row.
    function detailMenu(g) {
        const look = detailLook(), d = opened.get(g);
        const again = () => { for (const k of opened.keys()) askDetail(k); };
        return {
            g,
            get texts() { return look.texts; },
            get values() { return look.values; },
            get sorted() { return look.sorted; },
            name: c => d.header[c],
            apply: again,
            sort(c, descending) { look.sorted = c === null ? null : { column: c, descending }; closeMenu(); again(); view.focus(); },
            ask: (id, c) => vscode.postMessage({ type: 'detailValues', id, table, row: g, column: c, filters: lookFilters(look) }),
            book: false,
        };
    }
    let chart = null;                 // the chart shown, when the tab is one
    let page = null;                  // the page shown (a tab of text alone), when the tab is one
    // The shade of every other row: the one the table says for itself in a book (`stripes blue`), else the grid's.
    let defaultStripes = document.body.dataset.stripes || 'gray', tableStripes = null;
    const shade = () => { document.body.dataset.stripes = tableStripes || defaultStripes; };
    let editable = false;             // the grid is the editor of the file: cells are typed here
    let filterable = false;           // its rows can be filtered and sorted: a file's grid, and a table of a book
    let typing = null;                // the cell being typed into: { r, c, box }
    let fileRows = 0;                 // the rows of the file, of which a filter shows `rows`
    let filterTexts = [];             // what each column must hold, as typed under its name
    let filterValues = [];            // the values chosen for each column from the list of what it holds (none: all)
    let filterTimer = 0;
    let applied = { texts: [], values: [] };      // the conditions of the filter the rows are shown by
    let filtered = new Set();         // the columns that have a filter, as the extension last said
    let sorted = null;                // the column the rows are in the order of: { column, descending }
    let format = null;                // how the file is written, as the layout told it (a file edited in the grid)
    const SIGNS = { ',': 'comma', '\t': 'tab', ';': 'semicolon', '|': 'bar' };     // the signs between fields, and the words for them
    let menuId = 0, menuColumn = -1;
    let menuFor = null;               // whose columns the menu of a column filters: gridMenu, or a detailMenu
    let dragging = false;
    let frame = 0;
    let messageTimer = 0, tipTimer = 0, tipId = 0;

    function say(key, ...args) {
        return (words[key] || key).replace(/\{(\d)\}/g, (_, i) => args[+i]);
    }

    // The marks of the charts in their tabs: one for each family of shapes, not for each kind of chart (at the size of a
    // tab few shapes can be told apart: bars lying or stacked are bars, an area is a line). A kind with no family of its
    // own is of the bars; a new family is one line in each of these.
    const CHART_FAMILY = { bar: 'bar', barh: 'barh', stack: 'stack', hist: 'hist', line: 'line', area: 'area', scatter: 'scatter', pie: 'pie' };
    const CHART_KINDS = ['bar', 'barh', 'stack', 'hist', 'line', 'area', 'scatter', 'pie'];        // every kind, in the order a reader turns through them (as the server has them)
    // Whether a chart can be drawn as a kind: a pie is of one column (the book refuses a pie of more, SR233).
    const canBe = (c, kind) => kind !== 'pie' || c.series.length <= 1;
    const CHART_MARKS = {
        bar: '<svg viewBox="0 0 16 16" fill="currentColor"><rect x="2" y="9" width="3" height="5"/><rect x="6.5" y="5" width="3" height="9"/><rect x="11" y="2" width="3" height="12"/></svg>',
        line: '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor"><path d="M1.5 12l4-5.5 3.5 3 5.5-7" stroke-width="1.5" stroke-linejoin="round" stroke-linecap="round"/><rect x="1" y="14" width="14" height="1" fill="currentColor" stroke="none"/></svg>',
        barh: '<svg viewBox="0 0 16 16" fill="currentColor"><rect x="2" y="2" width="7" height="3"/><rect x="2" y="6.5" width="12" height="3"/><rect x="2" y="11" width="9" height="3"/></svg>',
        stack: '<svg viewBox="0 0 16 16" fill="currentColor"><rect x="2" y="10" width="3" height="4"/><rect x="2" y="7" width="3" height="2" opacity="0.55"/><rect x="6.5" y="8" width="3" height="6"/><rect x="6.5" y="3" width="3" height="4" opacity="0.55"/><rect x="11" y="9" width="3" height="5"/><rect x="11" y="5" width="3" height="3" opacity="0.55"/></svg>',
        hist: '<svg viewBox="0 0 16 16" fill="currentColor"><rect x="1.5" y="10" width="3" height="4"/><rect x="4.75" y="5" width="3" height="9"/><rect x="8" y="3" width="3" height="11"/><rect x="11.25" y="8" width="3" height="6"/></svg>',
        area: '<svg viewBox="0 0 16 16"><path d="M1.5 14V11l4-4.5 3.5 3 5.5-6V14z" fill="currentColor" opacity="0.45"/><path d="M1.5 11l4-4.5 3.5 3 5.5-6" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round" stroke-linecap="round"/></svg>',
        scatter: '<svg viewBox="0 0 16 16" fill="currentColor"><circle cx="3.5" cy="11" r="1.5"/><circle cx="7" cy="7.5" r="1.5"/><circle cx="10" cy="9.5" r="1.5"/><circle cx="12.5" cy="4" r="1.5"/><rect x="1" y="14" width="14" height="1"/></svg>',
        pie: '<svg viewBox="0 0 16 16"><circle cx="8" cy="8" r="6" fill="none" stroke="currentColor" stroke-width="1.3"/><path d="M8 8V2a6 6 0 0 1 5.2 9z" fill="currentColor"/></svg>',
    };

    // The marks of the other tabs: a table (and a view, which is a table laid out) by a small grid, a pair by a beginning
    // (the dot) joined to its end (the ring), a page by lines of text.
    const TAB_MARKS = {
        pair: '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor"><path d="M5.5 8h3.2" stroke-width="1.4"/><circle cx="3.6" cy="8" r="2.4" fill="currentColor" stroke="none"/><circle cx="11.6" cy="8" r="2.4" stroke-width="1.3"/></svg>',
        table: '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor"><rect x="1.5" y="2.5" width="13" height="11" rx="1"/><path d="M1.5 6.5h13M1.5 10h13M6.5 2.5v11"/></svg>',
        page: '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"><path d="M2 3.5h12M2 6.8h12M2 10.1h12M2 13.4h7"/></svg>',
    };
    function markOf(drawing) {
        const mark = el('span', 'mark');
        mark.innerHTML = drawing;
        return mark;
    }

    // The two kinds of mark of a row, told apart (DESIGN.md §11.71): a condition marks it (`mark CONDITION`: the number
    // in yellow, the row shaded), and a `mark at` names it, bookmarked by its line or key (a ★ of its own color). A row
    // may be both. Of a book's row the server says why it is marked (`markBy`); of a row of a file's grid, `named` and
    // `byCondition`.
    function markKinds(d) {
        if (typeof d.mark === 'string') return { named: !!d.named, condition: !!d.byCondition || !d.named };
        const named = !!(d.markBy && d.markBy.named);
        return { named, condition: !!(d.markBy && d.markBy.by && d.markBy.by.length) || !named };
    }
    // What is said of a marked row (DESIGN.md §3.47): the names it is bookmarked by (`mark NAME = ROW`), where it is written
    // (of a file's grid: the book and the table that mark it), and the conditions that mark it. The color and the ★ tell
    // the kinds apart: the words of the grammar for them are not said.
    function markInfo(d, where) {
        const names = (d.markBy ? d.markBy.names : d.names) || [];
        const by = d.markBy && d.markBy.by ? d.markBy.by.map(b => b.text) : [];
        return { names, where: where || '', by };
    }
    function markLines(info) {
        return [info.names.join(', '), info.where, ...info.by.map(text => say('markCondition', text))].filter(Boolean);
    }
    function markLook(row, number, d, where) {
        const kinds = markKinds(d);
        const info = markInfo(d, where);
        if (kinds.condition) row.classList.add('marked');
        if (kinds.named) {
            row.classList.add('named');
            // The name by the number, where the eye is when the grid is scrolled across (the numbers stay at the left).
            if (info.names.length > 0) {
                const name = info.names.join(', ');
                number.prepend(el('span', 'mark-name', name));
                // (Measured as it is drawn, with the ★ and the room after the name. Reckoned from the letters, the room was
                // wider than the name, and a blank stood at the left of the ★.)
                const room = Math.min(Math.ceil(nameWidth(name, number) + 2), NAME_ROOM);
                if (room > nameRoom) { nameRoom = room; queueMicrotask(() => { resize(); draw(); }); }
            }
            const star = el('span', 'named-star', '★');
            number.prepend(star);
            // A press on the ★ (or the name by it) of a book's row: the text of the book goes to the line that bookmarks
            // it, `mark NAME = ROW` or `mark at …`, opened if it is not in sight (as the lines a row's menu goes to: the
            // ★ is pressed to go there, where a cell is pressed to be selected). The row is selected as by any press on
            // its number.
            const line = d.markBy && d.markBy.line;
            if (typeof line === 'number') {
                for (const part of [star, number.querySelector('.mark-name')]) {
                    if (!part) continue;
                    part.classList.add('goes');
                    part.addEventListener('mousedown', e => { if (e.button === 0) reveal(line); });
                }
            }
        }
        number.title = markLines(info).join('\n');
        row.markInfo = info;
    }
    // How wide the ★ and a name by a row's number are drawn: in the font of the numbers, the name a little smaller and
    // bold, the ★ smaller still, each with the room after it (grid.css: .named-star, .mark-name).
    let nameMeasure = null;
    function nameWidth(name, number) {
        if (!nameMeasure) {
            const style = getComputedStyle(number.isConnected ? number : body);
            nameMeasure = { context: document.createElement('canvas').getContext('2d'), size: parseFloat(style.fontSize) || 13, family: style.fontFamily };
        }
        const { context, size, family } = nameMeasure;
        context.font = `600 ${size * 0.9}px ${family}`;
        const text = Math.min(context.measureText(name).width, 140);
        context.font = `600 ${size * 0.8}px ${family}`;
        return context.measureText('★').width + 3 + text + 6;
    }

    function el(tag, className, text) {
        const node = document.createElement(tag);
        if (className) node.className = className;
        if (text !== undefined && text !== null) node.textContent = text;
        return node;
    }

    // What the page asks of the extension; for a book, about the table it shows.
    // Whether a cell of this column is typed here: in the grid of a file, every one; in a table of a book, a cell of
    // its data, unless the table is read only (`readonly`), calculated (a pivot) or of a file that is only read.
    function typed(c) {
        if (editable) return true;
        if (!book || table === null || kinds[c] !== 'data') return false;
        const shown = (book.tables || []).find(t => t.name === table);
        return !!shown && !!shown.typed;
    }

    // The table of the book that is shown, when one is.
    function shownTable() { return book && table !== null ? (book.tables || []).find(t => t.name === table) || null : null; }
    // Whether a row is shown under the last, to type a new one into: a table whose cells are typed, with all its rows
    // in their own order (a new row of a filtered table might not be among those shown).
    // (Not of a table that reads several files: a new row, or a new column, would not know which file it is of.)
    const ofOneFile = t => !/, /.test(t.origin || '');
    // Whether the table has a row under its last to type a new one into: a file's grid while every row is shown in the
    // file's order, a book's table typed into that reads one file and is not filtered or sorted.
    function grows() {
        if (editable) return columns > 0 && filtered.size === 0 && !sorted;
        const t = shownTable(); return !!t && !!t.typed && !t.filter && t.columns.length > 0 && ofOneFile(t);
    }
    function isNewRow(r) { return !vis && r === tableRows && grows(); }

    function send(type, payload) {
        // With rows opened under a pivot's rows, the rows of the page are not those of the table: what is sent is the table's.
        if (vis && payload && type !== 'rows') {
            payload = Object.assign({}, payload);
            if (typeof payload.row === 'number') {
                const at = place(payload.row);
                // A row that stands over others is no row of the table: there is no cell of it to show or to explain.
                if (at.d === -2 && (type === 'jump' || type === 'explain')) return;
                payload.row = at.g;
                // (Of a row that stands over others, the marked row after it may be the first under it; of a line under an
                // opened row, the one before it may be that row.)
                if (type === 'nextMark' && at.d === -2 && !payload.back) payload.row = at.g - 1;
                if (type === 'nextMark' && at.d >= 0 && payload.back) payload.row = at.g + 1;
            }
            if (payload.block) {
                const first = place(payload.block.firstRow), last = place(payload.block.lastRow);
                payload.block = Object.assign({}, payload.block, { firstRow: first.d >= 0 ? first.g + 1 : first.g, lastRow: last.d === -2 ? last.g - 1 : last.g });
                if (payload.block.firstRow > payload.block.lastRow) return;
            }
        }
        vscode.postMessage(Object.assign({ type }, payload || {}, table === null ? {} : { table }));
    }

    function reveal(line) {
        clearTimeout(pointing);
        vscode.postMessage({ type: 'reveal', line });
    }

    // A click on a cell or a name of a book's table: the text of the book, where it is in sight, goes to the line that
    // says the column. The keys stay in the grid. After a moment, so that the second press of a double click (which
    // goes to where the cell itself is written) comes first and calls it off.
    let pointing = 0;
    function point(c) {
        clearTimeout(pointing);
        if (table === null || !lines[c]) return;
        const line = lines[c];
        pointing = setTimeout(() => vscode.postMessage({ type: 'reveal', line, quiet: true }), 300);
    }

    // ---- from the extension ----

    window.addEventListener('message', event => {
        const m = event.data;
        if (m.type === 'kept') { keptWidths = m.widths || {}; return; }
        if (m.type === 'dataFiles') { showFiles(m.groups || []); return; }
        if (m.type === 'zoom') { zoomTo(m.zoom, -1, -1); return; }
        // What is selected in the book's text, when it is in a text of the book: marked here on the same letters.
        if (m.type === 'selected') { selectedInText = m.line === undefined ? null : { line: m.line, from: m.from, to: m.to }; paintSelected(true); return; }
        // The line of the book the cursor is on: what that line says is marked here (paintLine).
        if (m.type === 'line') { bookLine = m.line || 0; bookHead = m.head || 0; bookNames = Array.isArray(m.names) ? m.names : []; paintLine(true); return; }
        // The rows a number of a text is of, asked for when it was pressed (null: it is of none after all).
        if (m.type === 'quoteRows') {
            const entry = quoteRows.find(q => q.id === m.id);
            if (!entry) return;
            if (m.rows) entry.data = m.rows; else quoteRows.splice(quoteRows.indexOf(entry), 1);
            placeQuoteRows();
            return;
        }
        // The rows a check is of, asked for when it was pressed in a list (null: it is of none after all).
        if (m.type === 'checkRows') {
            const entry = checkRows.find(q => q.id === m.id);
            if (!entry || !book) return;
            if (m.rows) entry.data = m.rows; else checkRows.splice(checkRows.indexOf(entry), 1);
            drawSummary();
            return;
        }
        // The first row of the table in front that the cursor's line keeps (a `subset`, a `mark where`): gone to when
        // no row it keeps is in sight, the rows in sight staying where they are otherwise.
        if (m.type === 'keptRow') {
            if (m.table !== table || m.line !== bookLine || body.querySelector('.row.at-line')) return;
            bringIntoView(shownOf(m.row), -1, 2);
            draw();
            return;
        }
        // Asked for from the book's text (the line over a table there): its tab.
        // (The books beside a file changed, one made, deleted or renamed: the line over its grid names them again.)
        if (m.type === 'where') { if (!book) { whereFile = m.where; drawWhere(); } return; }
        if (m.type === 'show') { for (const tab of tabs.children) if (tab.dataset.name === m.table) tab.click(); return; }
        if (m.type === 'chartImage') { chartPicture(m.as).then(data => vscode.postMessage({ type: 'chartImage', id: m.id, data }), () => vscode.postMessage({ type: 'chartImage', id: m.id })); return; }
        if (m.type === 'stripes') { defaultStripes = m.value; shade(); return; }
        if (m.type === 'layout') {
            // A CSV file on its own.
            words = m.words || words;
            book = null;
            table = null;
            tableStripes = null;
            shade();
            view.classList.remove('pivot');
            fieldsBar.hidden = true;
            levels = vis = whereOf = null;
            canOpen = false;
            opened.clear();
            summary.hidden = tabs.hidden = true;
            drawTrust();
            ({ rows, columns, header, widths, numbers } = m.layout);
            kinds = [];
            whereFile = m.where || { books: [], readOnly: !m.layout.editable };
            drawWhere();
            editable = !!m.layout.editable;
            // (Rows of JSON are read and not typed into: filtered and sorted all the same.)
            filterable = editable || !!m.layout.filterable;
            fileRows = m.layout.total ?? rows;
            format = editable && m.layout.encoding ? m.layout : null;
            formatText.textContent = format ? `${format.encoding.toUpperCase()} · ${say(SIGNS[format.delimiter] || 'comma')}` : '';
            formatText.title = format ? say('chooseFormat') : '';
            formatText.className = format ? 'format' : '';
            if (!format && m.layout.readOnly) { formatText.textContent = say('readOnly'); formatText.title = say('readOnlyWhy'); }
            // (The book of a CSV file is opened from the editor's title, where the other buttons are: nothing over the grid.)
            if (format) { topBar.hidden = true; topBar.replaceChildren(); }
            filterTexts = [];
            filterValues = [];
            applied = { texts: [], values: [] };
            filtered = new Set();
            sorted = null;
            closeMenu();
            filterBar.hidden = true;
            // Where the names carry the filter's button, a column is wide enough for its name and the button
            // (a letter of kana or kanji takes the room of two).
            const room = name => [...name].reduce((n, letter) => n + (letter.charCodeAt(0) > 0xFF ? 2 : 1), 0) * 8 + 22 + 24;
            widths = widths.map((w, c) => Math.max(pixels(w), editable ? Math.min(room(header[c] || ''), 360) : 0));
            useKept();
            kinds = types = lines = formulas = [];
            totals = null;
            adding = null;
            onlyStart = !!m.layout.reading;
            endWaiting = null;
            counted(rows);
            rebuild();
            fresh();
            layout();
        } else if (m.type === 'changed') {
            // The size and the header may have changed; the rows in view are asked for again.
            // What is shown stays until they arrive, so the grid does not flash while a cell is typed.
            // Other columns, or other names for them: the names are written anew.
            const grew = m.columns !== columns || m.header.some((name, i) => name !== header[i]);
            const [spread, top] = [scale(), topPlace()];
            ({ rows, columns, header } = m);
            fileRows = m.total ?? rows;
            counted(rows);
            rebuild();
            while (widths.length < columns) widths.push(96);
            // Other rows are shown now (a filter): nothing of what was shown is at its place any more.
            if (m.reset) { cache.clear(); selection = null; placed = null; view.scrollTop = 0; }
            stale();
            if (grew) { layout(); if (!book) drawWhere(); }
            else {
                resize();
                // So many rows more that they are spread over the page otherwise: the rows in view stay in view.
                if (!m.reset && scale() !== spread) goTop(top);
                draw();
            }
            // (All of a large file is read, and the cell is still where Ctrl+End took it: on to the end.)
            const w = endWaiting;
            onlyStart = false;
            endWaiting = null;
            if (w && !typing && selection && selection.r1 === w.r && selection.c1 === w.c) moveTo(lastRow(), w.c, w.extend);
        } else if (m.type === 'book') {
            words = m.words || words;
            showBook(m.book);
        } else if (m.type === 'rows') {
            if (!m.answer || (table !== null && m.answer.table !== table)) return;
            if (m.answer.level) {
                const known = overOf(m.answer.level);
                m.answer.rows.forEach((row, i) => known.cache.set(m.answer.from + i, row));
                schedule();
                return;
            }
            // (A row of a file a table reads says where it is there: what is typed into it is said so, see finish.)
            const files = m.answer.files || [];
            m.answer.rows.forEach((row, i) => {
                if (row.at && files[row.at[0]]) row.at = { file: files[row.at[0]].path, row: row.at[1], read: files[row.at[0]].read ?? null };
                cache.set(m.answer.from + i, row);
            });
            schedule();
        } else if (m.type === 'fields') {
            if (m.table === table && canOpen) drawFields(m.fields);
        } else if (m.type === 'detail') {
            if (m.table !== table || !m.detail) return;
            const d = m.detail, look = detailLook();
            // A condition of a filter the server could not read: the filters are put back as they were, and it says why.
            if (d.refused) {
                const good = look.good || { texts: [], values: [], sorted: null };
                Object.assign(look, { texts: good.texts.slice(), values: good.values.slice(), sorted: good.sorted });
                showMessage(d.refused, true);
                draw();
                return;
            }
            look.good = { texts: look.texts.slice(), values: look.values.slice(), sorted: look.sorted };
            const mine = keptWidths[DETAIL + d.source] || {};
            d.widths = d.header.map((name, c) => mine[name] || detailFit(d, c));
            opened.set(m.row, d);
            reshow();
        } else if (m.type === 'cursor') {
            if (table !== null && m.table !== table) return;
            cursorRow = m.row >= 0 ? shownOf(m.row) : m.row;
            // The cell the editor's cursor is in becomes the selected cell, when the editor says which.
            const column = m.column ?? -1;
            if (cursorRow >= 0 && column >= 0 && column < columns) selection = clamp({ r0: cursorRow, c0: column, r1: cursorRow, c1: column });
            if (cursorRow >= 0) bringIntoView(cursorRow, column < columns ? column : -1);
            // Drawn here and now, at the place just scrolled to: the row must be there to be marked,
            // and this must not hang on the browser telling of the scroll.
            draw();
        } else if (m.type === 'marks') {
            // The rows a book bookmarks in this file were found anew: the rows are asked for again, and marked as they come.
            stale();
            draw();
        } else if (m.type === 'markedRows') {
            // (An answer to an older question, or of another table, is dropped.)
            if (m.asked !== markRulerAsked || m.table !== table) return;
            markRulerShown = { rows: m.rows, count: m.count, named: m.named || [], names: m.names || [] };
            drawMarkRuler();
        } else if (m.type === 'markedDone') {
            // (Asked again before the first answer came: the bar runs on until the last is answered.)
            if (--marksAsked <= 0) { marksAsked = 0; marksBusy.hidden = true; marksBox.classList.remove('busy'); }
            if (looking > 0) looking--;
            if (typeof m.row === 'number' && m.table === table) keepRow(m.row);
        } else if (m.type === 'lookedDone') {
            if (looking > 0) looking--;
        } else if (m.type === 'lookedAt') {
            if (table === null || m.table === table) keepRow(m.row);
        } else if (m.type === 'markAt') {
            // None further that way: the row stays, and how many there are is said (the order has two ends, so that the
            // reader knows where in it the row is). Else the row is gone to, and which of how many it is.
            // (Of the rows bookmarked by their line: the count of all the marked ones stays as it was, and only what was gone to is said.)
            if (m.row < 0) { if (!m.named) markCount.textContent = m.count ? '– / ' + m.count.toLocaleString() : ''; showMessage(say(m.named ? (m.back ? 'noNamedBefore' : 'noNamedAfter') : m.back ? 'noMarkBefore' : 'noMarkAfter', (m.count ?? 0).toLocaleString()), false); return; }
            markCount.textContent = m.count ? (m.named ? '★ ' : '') + m.index.toLocaleString() + ' / ' + m.count.toLocaleString() : '';
            // (The row is one of the table: in a pivot laid out as an outline, it stands further down the page.)
            const c = selection ? selection.c1 : 0, r = seenAt(m.row);
            // The status bar says what the row is bookmarked as, and which of how many: `★ 最後の心拍 · Robot0.log:37245 · 2 / 5`.
            // (Said here, not when the row is selected: the row may come only after it is drawn, and the count is known here.)
            toldRow = r;
            showMessage(['★', ...markLines({ names: m.names || [], where: m.place || '', by: m.by || [] }), m.index.toLocaleString() + ' / ' + m.count.toLocaleString()].join(' · ').replace('★ · ', '★ '), false);
            select(r, c, r, c);
            // (With the rows round it: what comes before a marked row is often what tells why it is.)
            bringIntoView(r, c, MARK_MARGIN);
            draw();
        } else if (m.type === 'filtered') {
            // The columns that have a filter now. A filter that was refused (a condition that cannot be
            // read) is not among them: what is typed stays to be put right, and its column is not marked.
            filtered = new Set(m.columns);
            applied = { texts: filterTexts.slice(), values: filterValues.slice() };
            markFilters();
            // (A file's grid filtered has no row to type a new one into; unfiltered it has it again.)
            if (editable) { rebuild(); resize(); draw(); }
        } else if (m.type === 'filterRefused') {
            // What was asked could not be read: the rows are filtered as before, so the conditions are
            // put back to what they were. Not under the hands of someone typing into a box under a
            // name: a pattern half typed is refused too, and is about to be finished.
            if (filterBar.contains(document.activeElement)) return;
            filterTexts = applied.texts.slice();
            filterValues = applied.values.slice();
            if (!filterBar.hidden) buildFilters();
            markFilters();
        } else if (m.type === 'values') {
            if (m.id === menuId) listValues(m.values, m.complete);
        } else if (m.type === 'edge') {
            // Where Ctrl and ↑ or ↓ go, as the extension found it: taken if the active cell is where it was asked from.
            const w = edgeWaiting;
            if (!w || m.id !== w.id || !selection || selection.r1 !== w.r || selection.c1 !== w.c) return;
            edgeWaiting = null;
            const to = m.answer && typeof m.answer.row === 'number' ? m.answer.row : (w.step > 0 ? tableRows - 1 : 0);
            moveTo(to, w.c, w.extend);
        } else if (m.type === 'goto') {
            // A cell to go to: found by a search, or on a line that was asked for.
            selection = clamp({ r0: m.row, c0: m.column, r1: m.row, c1: m.column });
            bringIntoView(m.row, m.column);
            draw();
        } else if (m.type === 'explained') {
            if (m.id === tipId && m.text) showTip(m.text);
        } else if (m.type === 'say') {
            // What was typed into a cell of a book's table and not taken (a table that is read only, a row in a file
            // that is only read): the cell shows what it held again.
            if (m.bad && lastTyped && book) {
                const data = cache.get(lastTyped.r);
                if (data && data.cells[lastTyped.c] === lastTyped.value) { data.cells[lastTyped.c] = lastTyped.before; draw(); }
            }
            lastTyped = null;
            // (Nor was the row typed under the last added: what waited to be typed into it is dropped with it.)
            if (m.bad && adding) { cache.delete(adding.row); adding = null; counted(told); rebuild(); resize(); draw(); }
            showMessage(m.message, m.bad);
        }
    });

    function pixels(characters) {
        return Math.min(Math.max(characters * 8 + 22, 64), 360);
    }

    // Something else is shown now: nothing kept from before applies.
    function fresh() {
        cache.clear();
        nameRoom = 0;
        toldRow = -1;
        asked.clear();
        selection = null;
        cursorRow = -1;
        placed = null;
        view.scrollTop = view.scrollLeft = 0;
    }

    // The row that was selected stays selected, and in sight, wherever it is among the rows shown now: a row chosen among
    // the marked ones, or those a filter lets through, and then the rows round it looked at with every row shown again.
    // What asks for other rows says which row it is (`withRow`), and its column is kept here: a file's grid starts from
    // the top of them, with nothing selected. Asked again before the answer came, it is not said: its place is that among
    // rows no longer shown. What was said of the rows stays in the status bar (toldRow). DESIGN.md §11.377.
    let looking = 0, keptColumn = 0;
    function withRow(message) {
        if (looking++ > 0 || !selection) return message;
        keptColumn = selection.c1;
        return { ...message, row: selection.r1 };
    }
    function keepRow(row) {
        const r = shownOf(row);
        selection = clamp({ r0: r, c0: keptColumn, r1: r, c1: keptColumn });
        toldRow = r;
        bringIntoView(r, -1, MARK_MARGIN);
        draw();
    }

    // The same thing is shown, changed: its rows are asked for again, and those past its end are dropped.
    function stale() {
        for (const row of [...cache.keys()]) if (row >= rows) cache.delete(row);
        asked.clear();
        if (selection) selection = clamp(selection);
    }

    // ---- a book ----

    function showBook(next) {
        topBar.hidden = true;
        book = next;
        if (!book) {
            table = '';
            summary.hidden = false;
            summary.replaceChildren(el('p', 'empty', say('open')));
            drawTrust();
            tabs.hidden = true;
            rows = columns = 0;
            header = widths = numbers = kinds = types = lines = formulas = [];
            totals = null;
            fresh();
            layout();
            return;
        }
        drawSummary();
        // The table that was shown stays shown, where it was scrolled to, when the book still has it.
        const kept = book.tables.find(t => t.name === table);
        const drawn = (book.charts || []).find(c => c.name === table);
        const read = (book.pages || []).find(p => p.name === table);
        // (Nothing shown yet: what is written first in the book, a page before the tables if it stands before them.)
        const first = tabsOf()[0];
        if (read && !kept) usePage(read);
        else if (drawn && !kept) useChart(drawn);
        else if (!kept && first && first.page) usePage(first.page);
        else useTable(kept || book.tables[0], !!kept);
    }

    function useTable(t, same) {
        chart = null;
        page = null;
        view.hidden = false;
        chartBox.hidden = true;
        if (!t) {
            table = '';
            rows = columns = 0;
            header = widths = numbers = kinds = types = lines = formulas = [];
            totals = null;
            fresh();
        } else {
            const before = columns;
            if (t.name !== table) vscode.postMessage({ type: 'tab', table: t.name });
            table = t.name;
            if (!same) adding = null;
            counted(t.rowCount);
            tableStripes = t.stripes || null;
            shade();
            // A table of the book is filtered and sorted here as a file's grid is (a view and a chart are not).
            filterable = !t.view;
            // What the reader asked of it, as the server keeps it: the boxes and the marks say the same.
            const asked = t.filter || null;
            fileRows = asked ? asked.total : t.rowCount;
            if (!same || !filterBar.contains(document.activeElement)) {
                filterTexts = [];
                filterValues = [];
                for (const f of asked ? asked.filters : []) { filterTexts[f.column] = f.text || ''; if (f.values) filterValues[f.column] = f.values; }
                applied = { texts: filterTexts.slice(), values: filterValues.slice() };
            }
            filtered = new Set((asked ? asked.filters : []).map(f => f.column));
            sorted = asked && asked.sortColumn !== null && asked.sortColumn !== undefined ? { column: asked.sortColumn, descending: !!asked.descending } : null;
            if (!same) filterBar.hidden = true;
            canOpen = !!t.pivot;
            view.classList.toggle('pivot', canOpen);
            // A pivot: what it is made of, to put it together otherwise from here (asked of the book each time it is calculated).
            if (canOpen) vscode.postMessage({ type: 'fields', table: t.name }); else fieldsBar.hidden = true;
            levels = t.levels || null;
            hollow = levels && t.hollow ? new Set(t.hollow) : null;
            over.clear();
            if (same) {
                // The book was calculated again: the rows under the opened rows are asked for again (a row that is gone is closed).
                for (const g of [...opened.keys()]) { if (g >= tableRows) opened.delete(g); else askDetail(g, t.name); }
            } else { opened.clear(); closed.clear(); }
            rebuild();
            columns = t.columns.length;
            header = t.columns.map(c => c.name);
            numbers = t.columns.map(c => c.right);
            kinds = t.columns.map(c => c.kind);
            types = t.columns.map(c => c.type);
            lines = t.columns.map(c => c.line);
            formulas = t.columns.map(c => [c.formula ? `${c.name} = ${c.formula}` : null, c.note].filter(Boolean).join('\n'));
            totals = t.totals || null;
            totalLines = t.totalLines || [];
            // While a cell is typed the columns keep their widths, so that they do not jump about; a column whose values no
            // longer fit is widened, never narrowed (the data of a book changed on the disk, and a pivot's sums grew longer
            // than the cells left from before: "32,496.5 U…"). A width the reader chose stays (useKept).
            // (Wide enough for the name and the button of the column's filter beside it.)
            // (And in a pivot, the columns its rows are grouped by have the mark that opens a row before the name.)
            const fitting = t.widths.map((w, c) => Math.max(pixels(w), filterable ? Math.min(lettersOf(header[c] || '') * 8 + 46, 360) : 0) + (t.pivot && t.columns[c].kind === 'key' ? 18 : 0));
            widths = !same || before !== columns ? fitting : widths.map((w, c) => Math.max(w, fitting[c]));
            useKept();
            if (same) stale(); else fresh();
        }
        drawTabs();
        drawWhere();
        layout();
    }

    // The columns, each a link that scrolls the grid across to it (DESIGN.md §11.72); ƒ before those the book calculates.
    // What a column of a book's table is, in a line or two, for the popup over its link (DESIGN.md §11.87): how it is
    // calculated (its formula), or where it comes from and what it holds; and the note the book writes for it.
    function aboutColumn(c, t) {
        const type = c.type ? ' : ' + c.type : '';
        const what = c.formula ? `${c.name} = ${c.formula}${type}`
            : t.pivot ? say('aboutGroup') + type
            : (c.type || say(c.right ? 'aboutNumbers' : 'aboutText')) + (t.origin ? ' · ' + say('aboutData', t.origin) : '');
        return c.note ? what + '\n' + c.note : what;
    }

    function columnLinks(list) {
        if (!list.length) return;
        const span = el('span', 'columns');
        span.append(el('span', 'label', say('whereColumns')));
        list.forEach((c, i) => {
            const shown = c.name || say('column', i + 1);
            const link = el('a', 'column', (c.calculated ? 'ƒ ' : '') + shown);
            link.href = '#';
            // What the column is, in a line or two, when the mouse is over it; then what a press does (DESIGN.md §11.87).
            link.title = (c.about ? c.about + '\n' : '') + say('aboutGo');
            // (And the book's text, where it is in sight, goes to the line that says the column, as at a press on its name.)
            link.addEventListener('click', e => { e.preventDefault(); showColumn(i); point(i); });
            span.append(link);
        });
        where.append(span);
    }

    function drawWhere() {
        where.replaceChildren();
        where.className = '';
        const t = book && !page && !chart ? book.tables.find(x => x.name === table) : null;
        if (t) {
            where.className = 'book';
            // (Short: where its rows come from. What that means, when the mouse is over it: DESIGN.md §11.87.)
            const what = el('span', 'what', say(t.pivot ? 'wherePivotShort' : 'whereTableShort', t.origin || ''));
            // (Where its files are, when the mouse is over it; of a table of the files themselves that is what it is looked at
            // for, and stands in the line, to be pressed: DESIGN.md §11.424.)
            what.title = t.pivot ? say('wherePivot', t.origin || '')
                : !t.folder ? say('whereTable', t.origin || '')
                : t.folders > 1 ? say('whereTableUnder', t.origin || '', t.folder, t.folders) : say('whereTableIn', t.origin || '', t.folder);
            if (t.eachFile) {
                const files = el('span', 'what files');
                files.title = say('whereFiles');
                // (The words about the folder are the language's: the folder stands where they put it.)
                const [before, after] = (t.folder ? t.folders > 1 ? say('whereFilesUnderShort', '\u0001', t.folders) : say('whereFilesShort', '\u0001') : say('whereFilesNowhereShort')).split('\u0001');
                files.append(before);
                if (t.folder) {
                    const folder = el('a', 'folder', t.folder);
                    folder.href = '#';
                    folder.title = say('whereFolderGo');
                    folder.addEventListener('click', e => { e.preventDefault(); vscode.postMessage({ type: 'openFolder', table: t.name }); });
                    files.append(folder, after || '');
                }
                where.append(files);
            }
            where.append(what);
            // Every column, each a link that scrolls the grid across to it: in a table wider than the window, the way to a
            // column without dragging the bar. Those the book calculates have ƒ before them. (Of a pivot every column but
            // those it groups by is calculated: its line says where it is made from, and none has ƒ.)
            columnLinks(t.columns.map(c => ({ name: c.name, calculated: !t.pivot && c.kind === 'computed', about: aboutColumn(c, t) })));
            // (What is typed here goes into the file's grid, and stays there until it is saved: said, for it is not seen here.)
            if (book.unsaved && book.unsaved.length) where.append(el('span', 'unsaved', say('whereUnsaved', book.unsaved.join(', '))));
            // Sorted, filtered or cut to the marked rows here: said, with the way back to the book's order. Shown only by the
            // arrow of a column, it went unseen over the book's `sort` (DESIGN.md §11.63).
            const asked = !t.view ? t.filter : null;
            if (asked) {
                const name = c => (t.columns[c] && t.columns[c].name) || say('column', c + 1);
                const parts = [];
                if (asked.sortColumn !== null && asked.sortColumn !== undefined) parts.push(say('lookedSorted', name(asked.sortColumn), asked.descending ? '↓' : '↑'));
                if (asked.filters && asked.filters.length) parts.push(say('lookedFiltered', asked.filters.map(f => name(f.column)).join(', ')));
                if (asked.around !== null && asked.around !== undefined) parts.push(say('lookedMarked'));
                if (parts.length) {
                    where.append(el('span', 'looked', say('whereLooked', parts.join(', '))));
                    const back = el('a', 'unlook', say('lookedClear'));
                    back.href = '#';
                    back.addEventListener('click', e => { e.preventDefault(); sorted = null; markFilters(); send('sort', withRow({ column: null, descending: false, all: true })); view.focus(); });
                    where.append(back);
                    // (Sorted: the order can be written into the book's sort. The filters are not: DESIGN.md §11.64.)
                    if (asked.sortColumn !== null && asked.sortColumn !== undefined) {
                        const write = el('a', 'unlook', say('sortToBook'));
                        write.href = '#';
                        write.addEventListener('click', e => { e.preventDefault(); send('sortToBook', {}); view.focus(); });
                        where.append(write);
                    }
                }
            }
        } else if (!book && whereFile) {
            where.className = 'file';
            const what = el('span', 'what', say(whereFile.readOnly ? 'whereFileReadShort' : 'whereFileShort'));
            what.title = say(whereFile.readOnly ? 'whereFileRead' : 'whereFile');
            where.append(what);
            if (whereFile.books.length) {
                // Each book that reads the file, a link that opens it (DESIGN.md §11.83); past a handful, the rest are
                // chosen from a list. Then one more made, as Σ makes one.
                const read = el('span', 'read');
                read.append(el('span', 'label', say('whereReadByLabel')));
                const link = (text, title, message, more = '') => {
                    const a = el('a', 'books' + more, text);
                    a.href = '#';
                    a.title = title;
                    a.addEventListener('click', e => { e.preventDefault(); vscode.postMessage(Object.assign({ type: 'openBook' }, message)); });
                    read.append(a);
                };
                const most = 6, books = whereFile.books;
                const named = books.length > most ? books.slice(0, most - 1) : books;
                for (const name of named) link(name, say('whereOpenThisBook', name), { book: name });
                if (named.length < books.length) link(say('whereMoreBooks', books.length - named.length), say('whereMoreBooksWhy'), {});
                where.append(read);
                // (Apart from them, after a rule: those open a book that is there, this makes one that is not. Side by
                // side in one row they read as two links of one kind.)
                const make = el('a', 'books make', say('whereMakeAnother'));
                make.href = '#';
                make.title = say('whereMakeBookWhy');
                make.addEventListener('click', e => { e.preventDefault(); vscode.postMessage({ type: 'openBook', make: true }); });
                where.append(make);
            } else {
                // No book reads the file yet: what a book does for it is said, in words, where the eye is (the Σ at the
                // top right says nothing until it is pointed at). Pressed, as the Σ: a book made beside it, a pivot
                // chosen from its columns (DESIGN.md §11.75).
                const make = el('a', 'books', say('whereMakeBook'));
                make.href = '#';
                make.title = say('whereMakeBookWhy');
                make.addEventListener('click', e => { e.preventDefault(); vscode.postMessage({ type: 'openBook' }); });
                where.append(make);
            }
            // (The columns of the file, as a book's table lists its own: the way to a column of a wide file.)
            columnLinks(header.slice(0, columns).map((name, c) => ({ name: name || '', calculated: false, about: say(numbers[c] ? 'aboutNumbers' : 'aboutText') })));
        }
        where.hidden = !where.className;
    }

    function drawSummary() {
        // (A `warn` is not counted as a check: "6 of 7 checks hold" for a warning read as a check that failed. Soro-Lab
        // F0038. The warnings raised are said beside it.)
        // (How many of the checks hold is said at the foot, where it is in sight whatever is in front: see drawTrust.)
        const title = el('div', 'title');
        title.append(el('span', 'name', book.title || ''));
        // (The rows of a check that are open: asked for again of a book calculated again, those of before standing
        // until they come; and no longer open when the check is gone, or has no rows to tell now.)
        const keys = checkKeys();
        for (const entry of [...checkRows]) {
            const i = keys.indexOf(entry.key);
            if (i < 0 || !book.checks[i].opens) { checkRows.splice(checkRows.indexOf(entry), 1); continue; }
            if (entry.book !== book) askCheckRows(entry, i);
        }
        // The CSV files the book reads, opened beside it: in another pane than this one.
        // The button says what it opens: the file by its name when the book reads one, else how many (and names them
        // when the mouse is over it). "Open the Data" told neither what nor where.
        // (`db.csv as db`: the file. `sales-*.csv (12 files)`: a pattern, which stands for many.)
        const read = [...new Set(book.tables.filter(t => t.origin && !t.view && !t.pivot).flatMap(t => t.origin.replace(/ \([\d,]+ files\)$/, '').split(', ')).map(name => name.replace(/ as \S+$/, '')).filter(name => /\.(csv|tsv|tab)$/i.test(name)))];
        if (read.length > 0) {
            // One file: it is opened at a press. More (or a pattern): one is chosen from a list under the button (DESIGN.md
            // §11.80); opened all at once, a pattern buried the book under its tabs.
            const one = read.length === 1 && !/[*?]/.test(read[0]);
            const open = el('button', 'open-data', one ? say('openOne', read[0]) : say('openPick'));
            open.title = one ? say('openDataWhy') + '\n' + read[0] : say('openPickWhy');
            open.addEventListener('click', () => {
                if (one) { vscode.postMessage({ type: 'openData' }); return; }
                if (!filesMenu.hidden) { filesMenu.hidden = true; return; }
                filesUnder = open;
                vscode.postMessage({ type: 'dataFiles' });
            });
            title.append(open);
        }
        for (const v of book.values) {
            const chip = el('span', 'value' + (v.error ? ' err' : ''));
            chip.title = v.error || `${v.name} = ${v.formula}`;
            chip.append(el('span', 'name', v.name), el('span', 'eq', '='), el('span', 'text', v.text));
            // (What the data changed since the reader looked says what it was: see changedOf.)
            const moved = changedOf('value', c => c.name === v.name);
            if (moved) { chip.classList.add('changed'); chip.title = wasSaid(moved.was) + '\n' + chip.title; }
            chip.dataset.bookLines = v.line;
            chip.addEventListener('click', () => reveal(v.line));
            title.append(chip);
        }

        const list = el('div', 'list');
        // What does not hold comes first; a book whose checks all hold shows them folded into the line above.
        book.checks.forEach((c, i) => { if (!holds(c)) list.append(...checkItem(c, i, keys[i])); });
        for (const f of book.findings) {
            if (f.severity === 'info' || f.code === 'SR401' || f.code === 'SR402') continue;      // the checks are listed above
            list.append(findingItem(f));
        }
        // The solves: how each stands with the values written (its conditions, each with both its sides, and what its
        // objective comes to), and the button that solves it: the values found are written into the book.
        for (const s of book.solves || []) {
            const item = el('div', 'item solve ' + (s.wrong ? 'error' : s.holds ? 'ok' : 'warning'));
            // (Its `note`, what is asked and why: over its name, as a table's is over its tab.)
            const named = el('span', 'code', 'solve ' + s.name);
            if (s.note) named.title = s.note;
            item.append(el('span', 'mark', s.wrong ? '✗' : s.holds ? '✓' : '?'), named);
            if (s.objective) item.append(el('code', '', s.objective));
            if (s.wrong) item.append(el('span', 'message', s.wrong));
            for (const c of s.conditions) {
                const one = el('span', 'cond' + (c.holds ? '' : ' not'), (c.holds ? '✓ ' : '✗ ') + c.text);
                one.title = c.says;
                item.append(one);
            }
            if (!s.wrong) {
                const solve = el('button', 'solve-now', say('solve'));
                solve.type = 'button';
                solve.title = say('solveWhy');
                solve.addEventListener('click', e => { e.stopPropagation(); vscode.postMessage({ type: 'solve', name: s.name }); });
                item.append(solve);
            }
            item.dataset.bookLines = [s.line, ...s.conditions.map(c => c.line)].join();
            item.addEventListener('click', () => reveal(s.line));
            list.append(item);
        }
        // The book's own texts (about at the margin): what it is about, over every table.
        // (Given only what changed of it, the text standing where it is: see same.)
        // (A line with nothing on it is not drawn: a book of no title, no checks, no data file and no value had an empty line
        // over its text.)
        if (!book.title) title.querySelector(':scope > .name').remove();
        const parts = [title, list].filter(part => part.childElementCount > 0);
        summary.hidden = parts.length === 0 && !book.texts;
        const shownTexts = summary.querySelector(':scope > .texts');
        if (book.texts && shownTexts) {
            liftQuoteRows();
            same(shownTexts, textsOf(book.texts));
            for (const n of [...summary.childNodes]) if (n !== shownTexts) n.remove();
            shownTexts.before(...parts);
        } else summary.replaceChildren(...parts, ...(book.texts ? [textsOf(book.texts)] : []));
        placeQuoteRows();
        drawTrust();
        paintSelected(false);
        paintLine(false);
        fitHead();
        slideHead(headGone);
    }

    // ---- what the numbers of the book stand on, at the foot (DESIGN.md §11.476) ----
    //
    // Whatever tab is in front, and with the head folded away: how many of the checks hold, how many findings there
    // are, and as of when the files were read (when the last of them was written). Pressed, a list opens over it: every
    // check (those that do not hold first; one that holds with its sign, ✓, ✓? or –), every finding, the files with
    // their times. A check whose rows can be told (`opens`: those it does not hold for under a table, those a claim at
    // the margin counted) opens them under it when pressed, here and in the list at the head, as a number of a page
    // opens its rows. What is open is kept by the check's text (and which of the checks of that text): its line moves
    // as the book is typed into.
    const holds = c => c.failed === 0 && c.notEvaluated === 0;
    const checkRows = [];
    let checkAsked = 0;
    const trust = el('button', 'trust');
    trust.type = 'button';
    trust.hidden = true;
    document.getElementById('status').prepend(trust);
    const trustPanel = el('div', 'trust-panel');
    trustPanel.hidden = true;
    document.body.append(trustPanel);
    const showTrust = on => { trustPanel.hidden = !on; drawTrust(); };
    trust.addEventListener('click', () => showTrust(trustPanel.hidden));
    window.addEventListener('keydown', e => { if (e.key === 'Escape' && !trustPanel.hidden) { showTrust(false); e.stopPropagation(); } }, true);
    document.addEventListener('mousedown', e => { if (!trustPanel.hidden && !trustPanel.contains(e.target) && !trust.contains(e.target)) showTrust(false); });

    function checkKeys() {
        const seen = new Map();
        return book.checks.map(c => { const nth = seen.get(c.text) || 0; seen.set(c.text, nth + 1); return c.text + '\n' + nth; });
    }

    function askCheckRows(entry, index) {
        entry.book = book;
        entry.id = ++checkAsked;
        vscode.postMessage({ type: 'checkRows', id: entry.id, check: index });
    }

    // A check as the lists show it, and under it its rows when they are open.
    function checkItem(c, i, key) {
        const ok = holds(c), entry = checkRows.find(q => q.key === key);
        const item = el('div', 'item check ' + (ok ? 'ok' : c.failed > 0 && !c.warn ? 'error' : 'warning'));
        // (Said by its label when it has one, the formula over it: DESIGN.md §11.88.)
        const said = c.label ? el('span', 'label', c.label) : el('code', '', c.text);
        if (c.label) said.title = c.text;
        item.append(el('span', 'mark', c.failed > 0 ? '✗' : !ok ? '?' : c.tells === 'less' ? '✓?' : c.tells === 'nothing' ? '–' : '✓'), said);
        if (c.table) item.append(el('span', 'where', c.failed > 0 ? `${c.table} · ${c.failed}/${c.rows}` : c.table));
        const moved = changedOf('check', x => x.index === i);
        if (moved) {
            const was = el('span', 'was', say('was', signOf(moved.was)));
            was.title = wasSaid(signOf(moved.was));
            item.append(was);
        }
        if (c.opens) {
            item.append(el('span', 'opens', entry ? '▾' : '▸'));
            item.title = say(entry ? 'collapse' : 'checkRowsWhy');
        }
        item.dataset.bookLines = c.line;
        item.addEventListener('click', () => {
            if (!c.opens) { reveal(c.line); return; }
            // (Its rows open here: the text follows where it is in sight, and nothing is brought in front of this.)
            vscode.postMessage({ type: 'reveal', line: c.line, quiet: true });
            if (entry) checkRows.splice(checkRows.indexOf(entry), 1);
            else { const opened = { key, data: null }; checkRows.push(opened); askCheckRows(opened, i); }
            drawSummary();
        });
        if (!entry || !entry.data) return [item];
        return [item, rowsPanel(entry.data, () => { checkRows.splice(checkRows.indexOf(entry), 1); drawSummary(); })];
    }

    // A finding as the lists show it.
    function findingItem(f) {
        const item = el('div', 'item ' + f.severity);
        item.append(el('span', 'code', f.code), el('span', 'message', f.message));
        if (changedOf('finding', c => c.index === book.findings.indexOf(f))) item.append(el('span', 'was', say('newSince', sinceOf())));
        item.append(el('span', 'where', say('line', f.line)));
        item.dataset.bookLines = f.line;
        item.addEventListener('click', () => reveal(f.line));
        return item;
    }

    // ---- what the data changed since the reader last looked (DESIGN.md §11.478) ----
    //
    // A file the book reads grows, or a cell of one is typed: the numbers that came to something else are marked,
    // each saying what it was (`book.changed`, from the server: a number a text quotes, a value, a check, how many
    // rows a table has, a finding that is new; and with the rows of a table, the cells of the rows that have names).
    // What changes as the book itself is typed into is not marked. The foot says how many there are; its list names
    // them, what each was and is, and "Seen" there takes the marks away: from then on what changes is held against
    // the book as it stood then.
    const changedList = () => (book && book.changed ? book.changed.list : []);
    const changedOf = (kind, which) => changedList().find(c => c.kind === kind && which(c));
    const sinceOf = () => (book && book.changed ? whenOf(book.changed.since) : '');
    // (Null: it came to something over several lines, a table, or was not there: said to have changed, not from what.)
    const wasSaid = was => was === null || was === undefined ? say('changedSince', sinceOf()) : say('wasAt', was === '' ? '—' : was, sinceOf());
    // A check as it stood (`rows/failed/notEvaluated`), by its sign.
    const signOf = state => { const [rows, failed, not] = String(state).split('/').map(Number); return failed > 0 ? `✗ ${failed}/${rows}` : not > 0 ? '?' : '✓'; };

    // Where a text of the book is shown (by the line of the text): on a page, under a table, with a chart, or over them all.
    function textAt(line) {
        const has = texts => (texts || []).find(x => x.line === line);
        let text = has(book.texts);
        if (text) return { text };
        for (const p of book.pages || []) if ((text = has(p.texts))) return { text, page: p };
        for (const t of book.tables) if ((text = has(t.texts))) return { text, table: t };
        for (const c of book.charts || []) if ((text = has(c.texts))) return { text, chart: c };
        return null;
    }

    // One thing changed, in the list at the foot: what it is, what it was and what it is now; pressed, it is gone to.
    function changedItem(c) {
        const item = el('div', 'item moved');
        const turn = (was, now) => [el('span', 'before', was === null || was === undefined ? '…' : was === '' ? '—' : was), el('span', 'arrow', '→'), el('span', 'after', now === null || now === undefined ? '…' : now)];
        const show = name => { for (const tab of tabs.children) if (tab.dataset.name === name) tab.click(); };
        if (c.kind === 'value') {
            const v = book.values.find(x => x.name === c.name);
            item.append(el('span', 'label', c.name), ...turn(c.was, c.now));
            if (v) { item.dataset.bookLines = v.line; item.addEventListener('click', () => reveal(v.line)); }
        } else if (c.kind === 'table') {
            item.append(el('span', 'label', c.name), ...turn(c.was, say('rowsNow', c.now)));
            item.addEventListener('click', () => show(c.name));
        } else if (c.kind === 'chart') {
            item.append(el('span', 'label', c.name), el('span', 'was', say('changedSince', sinceOf())));
            item.addEventListener('click', () => show(c.name));
        } else if (c.kind === 'check') {
            const k = book.checks[c.index];
            item.append(k.label ? el('span', 'label', k.label) : el('code', '', k.text), ...turn(signOf(c.was), signOf(`${k.rows}/${k.failed}/${k.notEvaluated}`)));
            item.dataset.bookLines = k.line;
            item.addEventListener('click', () => reveal(k.line));
        } else if (c.kind === 'finding') {
            const f = book.findings[c.index];
            item.classList.add(f.severity);
            item.append(el('span', 'code', f.code), el('span', 'message', f.message), el('span', 'was', say('newSince', sinceOf())));
            item.dataset.bookLines = f.line;
            item.addEventListener('click', () => reveal(f.line));
        } else if (c.kind === 'quote') {
            item.append(el('code', '', c.name), ...turn(c.was, c.now));
            item.addEventListener('click', () => {
                // Its text is brought in front (the page, the table or the chart it is of), and the quote is selected
                // in the book's text, which marks what it came to here.
                const at = textAt(c.line), s = at && at.text.spans ? at.text.spans[c.span] : null;
                if (!at) return;
                if (at.page && at.page.name !== table) usePage(at.page);
                else if (at.table && at.table.name !== table) useTable(at.table, false);
                else if (at.chart && at.chart.name !== table) useChart(at.chart);
                if (!s) return;
                selectedInText = { line: c.line, from: { line: s[0], ch: s[1] }, to: { line: s[0], ch: s[2] } };
                paintSelected(true);
                vscode.postMessage({ type: 'select', line: c.line, fromLine: s[0], fromCh: s[1], toLine: s[0], toCh: s[2] });
            });
        }
        return item;
    }

    // A time as the server says it (ISO 8601), by this reader's clock: without its year when that is this year.
    function whenOf(iso) {
        const at = new Date(iso), two = n => String(n).padStart(2, '0');
        if (isNaN(at)) return '';
        const day = two(at.getMonth() + 1) + '-' + two(at.getDate()) + ' ' + two(at.getHours()) + ':' + two(at.getMinutes());
        return at.getFullYear() === new Date().getFullYear() ? day : at.getFullYear() + '-' + day;
    }

    function drawTrust() {
        trust.hidden = !book;
        if (!book) { trustPanel.hidden = true; return; }
        const checks = book.checks.filter(c => !c.warn), held = checks.filter(holds).length;
        // (A check that does not hold is counted as a check, not again as a finding; a `warn` raised is a warning.)
        const found = book.findings.filter(f => f.code !== 'SR401');
        const errors = found.filter(f => f.severity === 'error').length, warnings = found.filter(f => f.severity === 'warning').length;
        const count = el('span', 'checks ' + (checks.length === 0 ? 'none' : held === checks.length ? 'ok' : 'bad'),
            checks.length === 0 ? say('trustNoChecks') : (held === checks.length ? '✓ ' : '✗ ') + say('trustChecks', held, checks.length));
        // (The checks that hold are said here alone: the cursor on the line of one marks this. See paintLine.)
        count.dataset.bookLines = book.checks.filter(c => !c.warn && holds(c)).map(c => c.line).join();
        const parts = [count];
        if (errors > 0) parts.push(el('span', 'findings bad', say('trustErrors', errors)));
        if (warnings > 0) parts.push(el('span', 'findings warn', say('trustWarnings', warnings)));
        if (errors + warnings === 0) parts.push(el('span', 'findings', say('trustNoFindings')));
        if (book.read && book.read.latest) parts.push(el('span', 'read', say('trustRead', whenOf(book.read.latest))));
        // (And how many things the data changed since the reader looked: see changedOf.)
        const moved = changedList();
        if (moved.length > 0) parts.push(el('span', 'changed', '● ' + say('trustChanged', moved.length)));
        trust.replaceChildren(...parts);
        trust.title = say('trustWhy');
        trust.setAttribute('aria-expanded', String(!trustPanel.hidden));
        if (trustPanel.hidden) return;

        const keys = checkKeys(), scrolled = trustPanel.scrollTop;
        const close = el('button', 'close', '×');
        close.type = 'button';
        close.addEventListener('click', () => showTrust(false));
        const head = (text, more) => { const h = el('div', 'head', text); if (more) h.append(el('span', 'more', more)); return h; };
        const all = [close];
        // What the data changed, first: each with what it was and is, and the button that takes the marks away.
        if (moved.length > 0) {
            const top = head(say('trustHeadChanged', sinceOf()), String(moved.length));
            const seen = el('button', 'seen', say('trustSeen'));
            seen.type = 'button';
            seen.title = say('trustSeenWhy');
            seen.addEventListener('click', () => vscode.postMessage({ type: 'seen' }));
            top.append(seen);
            all.push(top, ...moved.map(changedItem));
        }
        all.push(head(say('trustHeadChecks'), checks.length === 0 ? '' : held + '/' + checks.length));
        if (book.checks.length === 0) all.push(el('div', 'none', say('trustNoChecksWhy')));
        // What does not hold first, then what could not be decided, then what holds: each in the order of the book.
        const order = c => c.failed > 0 ? 0 : !holds(c) ? 1 : 2;
        for (const { c, i } of book.checks.map((c, i) => ({ c, i })).sort((a, b) => order(a.c) - order(b.c) || a.i - b.i)) all.push(...checkItem(c, i, keys[i]));
        const said = book.findings.filter(f => f.code !== 'SR401' && f.code !== 'SR402');
        all.push(head(say('trustHeadFindings'), String(said.length)));
        for (const f of said) all.push(findingItem(f));
        if (book.read) {
            all.push(head(say('trustHeadRead'), String(book.read.files)));
            const files = el('table', 'files');
            for (const f of book.read.list) {
                const row = el('tr'), name = el('td', 'name' + (PLACE.test(f.name + ':1') ? ' go' : ''), f.name);
                // (Pressed, the file is opened at its first line, as a place is.)
                if (PLACE.test(f.name + ':1')) name.addEventListener('click', () => vscode.postMessage({ type: 'openPlace', place: f.name + ':1' }));
                row.append(name, el('td', 'when', f.written ? whenOf(f.written) : ''));
                files.append(row);
            }
            all.push(files);
            if (book.read.files > book.read.list.length) all.push(el('div', 'none', say('trustMoreFiles', (book.read.files - book.read.list.length).toLocaleString())));
        }
        trustPanel.replaceChildren(...all);
        trustPanel.style.bottom = window.innerHeight - trust.parentElement.getBoundingClientRect().top + 2 + 'px';
        trustPanel.scrollTop = scrolled;
    }

    // ---- the texts of a book (about): Markdown, made into HTML by the extension ----

    // What a text may be made of. The HTML comes from VS Code's own Markdown, but the text is anyone's: what is not a
    // part of plain Markdown (a script, a frame, a form, a picture from elsewhere, a handler on an element) is taken out.
    const TEXT_TAGS = new Set(['P', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'UL', 'OL', 'LI', 'STRONG', 'EM', 'B', 'I', 'CODE', 'PRE', 'BLOCKQUOTE',
        'TABLE', 'THEAD', 'TBODY', 'TR', 'TH', 'TD', 'A', 'HR', 'BR', 'DEL', 'S', 'SPAN', 'DIV', 'INPUT', 'SUP', 'SUB']);
    // What a score's style may say (Lily# says its music font, by a class and on a glyph): how its glyphs and lines are
    // drawn, and nothing that places a thing, hides it or fetches one (`url(…)`). A score's <style> is the page's, and
    // its rules reached the whole preview: a text could have hidden the checks, or laid a false one over them (the
    // review of 0.2.0). Each rule is kept within the score (`.lys-fence` before its selectors); a font is none of its.
    const DRAWING = new Set(['font-family', 'font-size', 'font-style', 'font-weight', 'fill', 'fill-opacity', 'stroke', 'stroke-width',
        'stroke-opacity', 'stroke-linecap', 'stroke-linejoin', 'stroke-dasharray', 'opacity', 'text-anchor', 'dominant-baseline', 'letter-spacing']);
    function drawingOnly(declarations) {
        const probe = document.createElement('span');
        probe.setAttribute('style', declarations);
        return drawn(probe.style);
    }
    function drawn(style) {
        const kept = [];
        for (let i = 0; i < style.length; i++) {
            const name = style[i], value = style.getPropertyValue(name);
            if (DRAWING.has(name) && !/url\s*\(|expression\s*\(|image-set|@import/i.test(value)) kept.push(`${name}: ${value}`);
        }
        return kept.join('; ');
    }
    function scoreStyle(text) {
        let sheet;
        try { sheet = new CSSStyleSheet(); sheet.replaceSync(text); } catch { return ''; }
        const kept = [];
        for (const rule of sheet.cssRules) {
            // (No @font-face: the music fonts are Lily#'s stylesheet's, loaded with the page, and a font named here
            // is the whole page's, the words of the checks too. Whatever the selectors say, within the score: as one
            // list, not cut at its commas, which may stand inside one of them. Code review of 2026-12-17.)
            if (rule instanceof CSSStyleRule) {
                const said = drawn(rule.style);
                if (said) kept.push(`.lys-fence :is(${rule.selectorText}) { ${said} }`);
            }
        }
        return kept.join('\n');
    }

    function cleaned(html) {
        const holder = document.createElement('template');
        holder.innerHTML = html;
        // `score`: in what Lily# drew for a ```lily# fence (a div of class lys-fence): a picture in SVG, with its own style.
        // It is kept, without what could act (a script, a handler, a link or a picture from elsewhere).
        const walk = (node, score) => {
            for (const child of [...node.children]) {
                const tag = child.tagName.toUpperCase();
                if (score && child.namespaceURI === 'http://www.w3.org/2000/svg') {
                    if (['SCRIPT', 'FOREIGNOBJECT', 'IMAGE', 'IFRAME', 'ANIMATE', 'SET', 'ANIMATETRANSFORM', 'ANIMATEMOTION', 'ANIMATECOLOR', 'MPATH', 'DISCARD'].includes(tag)) { child.remove(); continue; }
                    // (Its style sets the score alone, by how glyphs and lines are drawn: see scoreStyle.)
                    if (tag === 'STYLE') { child.textContent = scoreStyle(child.textContent); continue; }
                    for (const attribute of [...child.attributes]) {
                        const name = attribute.name.toLowerCase();
                        if (name.startsWith('on') || (name === 'href' || name === 'xlink:href') && !attribute.value.startsWith('#')) child.removeAttribute(attribute.name);
                        else if (name === 'style') {
                            const kept = drawingOnly(attribute.value);
                            if (kept) child.setAttribute('style', kept); else child.removeAttribute('style');
                        }
                    }
                    walk(child, true);
                    continue;
                }
                // (What is no part of a text goes with what is in it; a word in a tag that is merely unknown stays, as words.)
                if (['SCRIPT', 'STYLE', 'TEMPLATE', 'IFRAME', 'OBJECT', 'EMBED', 'SVG', 'MATH', 'FORM', 'BUTTON', 'TEXTAREA', 'SELECT', 'IMG', 'VIDEO', 'AUDIO', 'LINK', 'META'].includes(tag)
                    || child.tagName === 'INPUT' && child.getAttribute('type') !== 'checkbox') {
                    child.remove();
                    continue;
                }
                if (!TEXT_TAGS.has(child.tagName)) {
                    child.replaceWith(document.createTextNode(child.textContent));
                    continue;
                }
                // The classes Lily# names its scores by are kept: its stylesheet sets them (and nothing else of the page).
                const lys = (child.getAttribute('class') || '').split(/\s+/).filter(name => /^lys-[a-z-]+$/.test(name)).join(' ');
                for (const attribute of [...child.attributes]) {
                    const keep = child.tagName === 'A' && attribute.name === 'href' && /^https?:\/\//i.test(attribute.value)
                        || child.tagName === 'INPUT' && ['type', 'checked'].includes(attribute.name)
                        || child.tagName === 'OL' && attribute.name === 'start'
                        // (The line of the text a block is written on, as VS Code's Markdown marks it: a click goes there. See textsOf.)
                        || attribute.name === 'data-line' && /^\d+$/.test(attribute.value)
                        || (child.tagName === 'TH' || child.tagName === 'TD') && attribute.name === 'style' && /^text-align:\s*(left|right|center);?$/.test(attribute.value);
                    if (!keep) child.removeAttribute(attribute.name);
                }
                if (lys) child.setAttribute('class', lys);
                if (child.tagName === 'INPUT') child.disabled = true;
                walk(child, score || /(^| )lys-fence( |$)/.test(lys));
            }
        };
        walk(holder.content, false);
        return holder.content;
    }

    // Texts as they are shown: each block of one (a paragraph, a heading, an item of a list, a row of a table) leads,
    // clicked, to the line of the book it is written on; a link in it is opened by VS Code (outside this page).
    // VS Code's Markdown marks each block by its line in what it was given (data-line, from 0): the text with what it
    // quotes put in, when it quotes something, whose lines the server tells the text's lines of (shownLines; -1: the
    // warning over a book calculated on part of its files, of no line). The text's first line is under its md line.
    function textsOf(texts) {
        const box = el('div', 'texts');
        for (const text of texts) {
            const one = el('div', 'text');
            if (text.html) one.append(cleaned(text.html)); else one.append(el('pre', '', text.text));
            // (A place written as code, `db.csv:3`: it says that it can be pressed. See PLACE.)
            // (And one that is a cell of a table, as the rows a text quotes say where each is.)
            for (const code of one.querySelectorAll('code, td')) if (!code.closest('pre') && PLACE.test(code.textContent.trim())) code.classList.add('place');
            // (The lines are the element's, not the handler's: a text shown again keeps its element, and takes the line it
            // is on now, a line typed above it moving it. See same.)
            one.dataset.line = text.line ?? '';
            one.dataset.lines = text.html && text.shownLines ? text.shownLines.join(',') : '';
            // (As it is written and as it is shown, for what is selected to be found on either side: see drawnLetters.)
            one.dataset.map = JSON.stringify(text.html ? { text: text.text, shown: text.shown ?? null, shownLines: text.shownLines ?? null, spans: text.spans ?? null } : { text: text.text });
            one.addEventListener('click', e => {
                const link = e.target.closest ? e.target.closest('a[href]') : null;
                e.preventDefault();
                if (link) { vscode.postMessage({ type: 'openLink', url: link.getAttribute('href') }); return; }
                if (String(window.getSelection())) return;
                // A place written as code, or a cell of a table that is one: the file of the book is opened at that line.
                const place = e.target.closest ? e.target.closest('code.place, td.place') : null;
                if (place && one.contains(place)) { vscode.postMessage({ type: 'openPlace', place: place.textContent.trim() }); return; }
                if (one.dataset.line === '') return;
                // What a quote came to (a number, the rows of a table), pressed: the quote is selected in the book's
                // text, `{{ … }}` whole, and what it came to is marked here.
                const quote = quoteUnder(one, e.clientX, e.clientY);
                if (quote) {
                    selectedInText = { line: +one.dataset.line, from: { line: quote.line, ch: quote.from }, to: { line: quote.line, ch: quote.to } };
                    paintSelected(false);
                    vscode.postMessage({ type: 'select', line: +one.dataset.line, fromLine: quote.line, fromCh: quote.from, toLine: quote.line, toCh: quote.to });
                    // (A number the data changed since the reader looked: the foot says what it was.)
                    const at = (JSON.parse(one.dataset.map).spans || []).findIndex(s => s[0] === quote.line && s[1] === quote.from);
                    const moved = changedOf('quote', c => c.line === +one.dataset.line && c.span === at);
                    if (moved) showMessage(wasSaid(moved.was), false);
                    // (A place the quote came to, `{{ first(lost).at }}`: the file of the book is opened at that line.)
                    if (quote.place) vscode.postMessage({ type: 'openPlace', place: quote.place });
                    // (A number whose rows can be told: they open under it, and close when it is pressed again.)
                    if (quote.rows) toggleQuoteRows(one, quote);
                    return;
                }
                let line = +one.dataset.line;
                const block = e.target.closest ? e.target.closest('[data-line]') : null;
                // (A block that says no line is of the text's first: the text's own data-line is the line of the book.)
                if (block && block !== one && one.contains(block)) {
                    const at = +block.dataset.line, of = one.dataset.lines ? +one.dataset.lines.split(',')[at] : at;
                    if (Number.isInteger(of)) line += 1 + of;
                }
                vscode.postMessage({ type: 'reveal', line, quiet: true });
            });
            box.append(one);
        }
        return box;
    }

    // ---- what is selected in a text: in the book's text and here, the same letters (DESIGN.md §11.474) ----
    //
    // The editor says what is selected in a text of the book (`selected`: the text by the line of its `about` or
    // `page`, and two places of it as written), and the same letters are marked here; a cursor within a quote marks
    // what the quote came to. Letters selected here are told to the editor (`select`), which selects them in the text.
    // Which letter drawn is which letter written is worked out by textMap.js, block by block: VS Code's Markdown says
    // the line each block begins on (data-line), and within a block the letters stand in the order they are written.
    const TextMap = window.SoroTextMap;
    let selectedInText = null;

    // The letters of a text as they are drawn, in their order, each with where it is in the text shown; and the map
    // between the text shown and the text written. (A score and a chart in a text are pictures: none of their letters.)
    function drawnLetters(one) {
        const m = TextMap.mapOf(JSON.parse(one.dataset.map));
        const groups = new Map();
        const walker = document.createTreeWalker(one, NodeFilter.SHOW_TEXT);
        let key = 0, order = 0;
        for (let node = walker.nextNode(); node; node = walker.nextNode()) {
            const parent = node.parentElement;
            // (Nor the rows opened under a number: no letter of the text. See placeQuoteRows.)
            if (!parent || parent.closest('svg, .lys-fence, .page-chart, .quote-rows')) continue;
            // (A letter in no block that says its line is of the block before it.)
            const block = parent.closest('[data-line]');
            if (block && block !== one && one.contains(block)) key = +block.dataset.line;
            if (!groups.has(key)) groups.set(key, []);
            groups.get(key).push({ node, order: order++ });
        }
        // A block is written from its line to the line the next block begins on.
        const begins = [...new Set([0, ...groups.keys(), ...[...one.querySelectorAll('[data-line]')].map(b => +b.dataset.line)])].sort((a, b) => a - b);
        const letters = [];
        for (const [line, nodes] of groups) {
            if (line >= m.starts.length) continue;
            const next = begins[begins.indexOf(line) + 1];
            const from = m.starts[line], to = next !== undefined && next < m.starts.length ? m.starts[next] : m.shown.length;
            const at = TextMap.align(nodes.map(n => n.node.nodeValue).join(''), m.shown.slice(from, to));
            let i = 0;
            for (const { node, order } of nodes)
                for (let k = 0; k < node.nodeValue.length; k++, i++) if (at[i] >= 0) letters.push({ node, i: k, at: from + at[i], order });
        }
        letters.sort((a, b) => a.order - b.order || a.i - b.i);
        return { m, letters };
    }

    // What is selected in the book's text is marked in each text shown that it is of (a highlight: the page is not
    // changed, and what the reader selects here stays). `bring`: the editor moved, and what is marked is brought into view.
    function paintSelected(bring) {
        if (!TextMap || !window.Highlight || !window.CSS || !CSS.highlights) return;
        const ranges = [], s = selectedInText;
        if (s) for (const one of document.querySelectorAll('.texts .text')) {
            if (one.dataset.line !== String(s.line) || !one.dataset.map || one.offsetParent === null) continue;
            const { m, letters } = drawnLetters(one);
            const span = TextMap.shownRange(m, s.from, s.to);
            const inside = span ? letters.filter(l => l.at >= span[0] && l.at < span[1]) : [];
            if (inside.length === 0) continue;
            const range = document.createRange();
            range.setStart(inside[0].node, inside[0].i);
            range.setEnd(inside[inside.length - 1].node, inside[inside.length - 1].i + 1);
            ranges.push(range);
        }
        if (ranges.length > 0) CSS.highlights.set('soro-selected', new Highlight(...ranges)); else CSS.highlights.delete('soro-selected');
        const first = bring && ranges.length > 0 ? ranges[0].startContainer.parentElement : null;
        if (first) first.scrollIntoView({ block: 'nearest', inline: 'nearest' });
    }

    // The line of the book the editor's cursor is on (from 1; 0: none that is told) marks what that line says, wherever
    // it is shown: the name of a column of the table in front, a value, a check that does not hold or the count of
    // those that do, a finding, a solve, and the tab of the table, chart or page the line is of (its own line, a
    // column's, a text's): which tab to press to see it. No tab is changed for it. Each thing drawn says the lines it
    // is of (data-book-lines). `bring`: the cursor moved, and the column's name is brought into view.
    // A tab is marked too when the line is anywhere under its own (`bookHead`: the line at the margin the cursor's line
    // is under; the tab says its own line, data-book-head): a `sort`, a `where`, a `subset` of a table that is not in front.
    // A row of the table in front says the lines whose condition keeps it (a `subset`, a `mark where`: `of`, from the
    // server), and is marked with the cursor on one of them.
    let bookLine = 0, bookHead = 0, bookNames = [];

    // Whether the cursor's line says the column `c` of the table in front: the line that declares it (`col seconds :
    // int`); or, the cursor on no such line, a line under the table that names it (`key id`, `sort seconds desc`,
    // `subset failed where status = "failed"`, `check seconds <= 60`: the names on the line, `bookNames`, as the
    // editor tells them).
    function lineSays(c) {
        if (!bookLine || !lines[c] && !header[c]) return false;
        if (lines[c] === bookLine) return true;
        if (lines.includes(bookLine) || !bookNames.includes(header[c])) return false;
        const on = document.querySelector('#tabs .tab.on');
        return !!on && on.dataset.bookHead === String(bookHead);
    }
    function paintLine(bring) {
        for (const one of document.querySelectorAll('.at-line')) one.classList.remove('at-line');
        if (!bookLine) return;
        const line = String(bookLine);
        for (const one of document.querySelectorAll('[data-book-lines]')) {
            if (!one.dataset.bookLines.split(',').includes(line) && one.dataset.bookHead !== String(bookHead)) continue;
            one.classList.add('at-line');
            // (Sideways only: the row at the top stays where it is.)
            if (bring && one.parentNode === head && one.dataset.c !== undefined) bringIntoView(Math.ceil(topPlace()), +one.dataset.c);
        }
        // (And the columns of the table in front that the line names, `key id`: see lineSays. The first is brought into view.)
        let brought = !bring;
        for (const cell of head.querySelectorAll('.cell[data-c]')) {
            if (cell.classList.contains('at-line') || !lineSays(+cell.dataset.c)) continue;
            cell.classList.add('at-line');
            if (!brought) { brought = true; bringIntoView(Math.ceil(topPlace()), +cell.dataset.c); }
        }
    }

    // The quote whose answer is under a point of a text (as written: { line, from, to }), or null. The letter there is
    // the one before the caret the point gives or the one after it, whichever the point is in.
    function quoteUnder(one, x, y) {
        if (!TextMap || !one.dataset.map || !document.caretRangeFromPoint) return null;
        const caret = document.caretRangeFromPoint(x, y), node = caret && caret.startContainer;
        if (!node || node.nodeType !== Node.TEXT_NODE || !one.contains(node)) return null;
        const { m, letters } = drawnLetters(one);
        const quoteOf = i => {
            const letter = letters.find(l => l.node === node && l.i === i);
            return letter ? TextMap.quoteAt(m, letter.at) : null;
        };
        const beside = [caret.startOffset - 1, caret.startOffset].filter(i => i >= 0 && i < node.nodeValue.length);
        for (const i of beside) {
            const letter = document.createRange();
            letter.setStart(node, i);
            letter.setEnd(node, i + 1);
            if ([...letter.getClientRects()].some(b => x >= b.left && x <= b.right && y >= b.top && y <= b.bottom)) return quoteOf(i);
        }
        // (The point in neither, as the page is made larger or smaller: the quote both are of, when they are of one.)
        const both = beside.map(quoteOf);
        return both.length > 0 && both.every(q => q && q.from === both[0].from && q.line === both[0].line) ? both[0] : null;
    }

    // ---- the rows a number of a page is of, opened under it (DESIGN.md §11.475) ----
    //
    // A text says `{{ count(lost) }}`, and shows 45. The server says which quotes came to a number whose rows it can
    // tell (textMap.js, rowQuotes): those are underlined with dots, and one pressed opens its rows under the block it
    // stands in, as the rows behind a row of a pivot open under it (the first 200, how many there are, each gone to by
    // a double click). Pressed again, or its ×, they close. What is open is kept by the text's element (kept from one
    // drawing to the next: see same), what the quote asks, and which of the quotes that ask it: the book is calculated
    // again at every key, and the rows are asked for again and put back under the number where it is then.
    const quoteRows = [];
    let quoteAsked = 0;
    // (How many colours the open ones are told apart by: grid.css, --open-0 … and ::highlight(soro-open-0) ….)
    const HUES = 6;

    // A place as a row's `at` and a page say it, a file and a line: `db.csv:3`, `internal/Robot.log:120`. Written as
    // code in a text, a cell of a table a text quotes, or the place of a row opened under a number: pressed, the file
    // is opened at that line (the server says which file of the book it is; of none, nothing happens). A place a
    // quote came to within a sentence is told by the server (textMap.js, placeQuotes), and pressed alike. A cell of
    // a table of the book that says one is pressed with Ctrl (a press alone selects the cell): see the mousedown of
    // the body.
    const PLACE = /^[^\s:"`][^"`]*\.[A-Za-z0-9]+:\d+$/;

    function askQuoteRows(entry) {
        entry.book = book;
        entry.id = ++quoteAsked;
        vscode.postMessage({ type: 'quoteRows', id: entry.id, quote: entry.question });
    }

    function toggleQuoteRows(one, quote) {
        const all = TextMap.rowQuotes(drawnLetters(one).m), at = all.findIndex(q => q.line === quote.line && q.from === quote.from);
        if (at < 0) return;
        const question = all[at].question, nth = all.slice(0, at).filter(q => q.question === question).length;
        const open = quoteRows.findIndex(q => q.one === one && q.question === question && q.nth === nth);
        if (open >= 0) { quoteRows.splice(open, 1); placeQuoteRows(); return; }
        // (Each in a colour of its own while it is open, its number in the text and its rows alike: the first of the
        // colours that no other open one has.)
        const taken = new Set(quoteRows.map(q => q.hue));
        let hue = 0;
        while (taken.has(hue) && hue < HUES - 1) hue++;
        const entry = { one, question, nth, hue, data: null };
        quoteRows.push(entry);
        askQuoteRows(entry);
    }

    // (Taken out before a text is drawn again: what is drawn is held against the text alone. See same.)
    function liftQuoteRows() {
        // (Those of the texts: the rows open under a check are drawn with its list.)
        for (const panel of document.querySelectorAll('.texts .quote-rows')) panel.remove();
    }

    const quotePanel = entry => rowsPanel(entry.data, () => { quoteRows.splice(quoteRows.indexOf(entry), 1); placeQuoteRows(); });

    // Rows as the server tells them under what they are of (a number of a page, a check): what went over them as it
    // is written, how many they are, and the first of them; `shut` closes them.
    function rowsPanel(d, shut) {
        const panel = el('div', 'quote-rows');
        const top = el('div', 'said');
        const close = el('button', 'close', '×');
        close.type = 'button';
        close.title = say('collapse');
        close.addEventListener('click', shut);
        top.append(el('code', '', d.said), el('span', 'count', say('rowsBehind', d.total.toLocaleString(), d.source)), close);
        panel.append(top);
        if (d.rows.length > 0) {
            const scroll = el('div', 'scroll'), list = el('table'), names = el('tr');
            names.append(el('th', 'place'));
            d.header.forEach((name, c) => names.append(el('th', d.right[c] ? 'right' : '', name)));
            list.append(names);
            for (const r of d.rows) {
                // (Of a `max` or a `min`, the rows that hold it are the first, and stand out.)
                const row = el('tr', (r.mark ? 'marked' : '') + (r.number <= (d.held || 0) ? ' held' : ''));
                row.title = say('quoteRowsGo');
                // (Its place, pressed: the file at that line. A row of no file is gone to where its cell is written.)
                const placed = r.place && PLACE.test(r.place);
                const where = el('td', 'place' + (placed ? ' go' : ''), r.place || String(r.number));
                if (placed) where.addEventListener('click', () => vscode.postMessage({ type: 'openPlace', place: r.place }));
                row.append(where);
                r.cells.forEach((value, c) => {
                    const cell = el('td', d.right[c] ? 'right' : '', value);
                    cell.addEventListener('dblclick', () => vscode.postMessage(placed ? { type: 'openPlace', place: r.place } : { type: 'jump', table: d.source, row: r.row, column: d.columns[c] }));
                    row.append(cell);
                });
                list.append(row);
            }
            scroll.append(list);
            panel.append(scroll);
        }
        if (d.total > d.rows.length) panel.append(el('div', 'more', say('moreRows', (d.total - d.rows.length).toLocaleString())));
        // (A press in it is none on the text: no line of the book is gone to for it.)
        panel.addEventListener('click', e => e.stopPropagation());
        return panel;
    }

    // The rows that are open, each put under the block its number stands in (an item of a list: within the item); and
    // the numbers that can be pressed, underlined. After every drawing of the texts.
    function placeQuoteRows() {
        liftQuoteRows();
        if (!TextMap) return;
        // (Under one block, in the order their numbers stand in it, whichever was opened first: each put after the
        // one before it.)
        const placed = [], under = new Map();
        for (const entry of [...quoteRows]) {
            const drop = () => quoteRows.splice(quoteRows.indexOf(entry), 1);
            if (!entry.one.isConnected) { drop(); continue; }
            const { m, letters } = drawnLetters(entry.one);
            const its = TextMap.rowQuotes(m).filter(q => q.question === entry.question)[entry.nth];
            const first = its && letters.find(l => l.at >= its.start && l.at < its.end);
            // (The quote is gone from the text, or the text is another's now: the tab was changed.)
            if (!first) { drop(); continue; }
            placed.push({ entry, first, at: its.start });
        }
        for (const { entry, first } of placed.sort((a, b) => a.at - b.at)) {
            // (The book was calculated again: the rows are asked for again, those of before standing until they come.)
            if (entry.book !== book) askQuoteRows(entry);
            if (!entry.data) continue;
            const panel = quotePanel(entry);
            panel.classList.add('hued');
            panel.style.setProperty('--hue', `var(--open-${entry.hue})`);
            let block = first.node.parentElement;
            const item = block.closest('li');
            if (item && entry.one.contains(item)) item.append(panel);
            else if (block === entry.one) entry.one.append(panel);
            else {
                while (block.parentElement !== entry.one) block = block.parentElement;
                (under.get(block) || block).after(panel);
                under.set(block, panel);
            }
        }
        paintQuotes();
    }

    function paintQuotes() {
        if (!TextMap || !window.Highlight || !window.CSS || !CSS.highlights) return;
        const ranges = [], changed = [], hued = Array.from({ length: HUES }, () => []);
        // (And the numbers the data changed since the reader looked, each by the place of its quote among the text's
        // spans: marked with a ground of their own. See changedOf.)
        const moved = changedList().filter(c => c.kind === 'quote');
        for (const one of document.querySelectorAll('.texts .text')) {
            if (!one.dataset.map || !one.dataset.map.includes('"spans":[')) continue;
            const { m, letters } = drawnLetters(one);
            const over = (start, end, into) => {
                const inside = letters.filter(l => l.at >= start && l.at < end);
                if (inside.length === 0) return;
                const range = document.createRange();
                range.setStart(inside[0].node, inside[0].i);
                range.setEnd(inside[inside.length - 1].node, inside[inside.length - 1].i + 1);
                into.push(range);
            };
            // (Underlined with the word after it, as far as it is pressed: `9 jobs`. One whose rows are open, in the
            // colour of those rows: which number each table under the text is of.)
            const asked = new Map();
            for (const q of TextMap.rowQuotes(m)) {
                const nth = asked.get(q.question) || 0;
                asked.set(q.question, nth + 1);
                const open = quoteRows.find(e => e.one === one && e.question === q.question && e.nth === nth);
                over(q.start, q.reach, open ? hued[open.hue] : ranges);
            }
            // (And a place a quote came to, which opens its file: underlined as a place written as code is.)
            for (const q of TextMap.placeQuotes(m)) over(q.start, q.end, ranges);
            const its = moved.filter(c => String(c.line) === one.dataset.line);
            if (its.length === 0) continue;
            const spans = JSON.parse(one.dataset.map).spans || [];
            for (const c of its) {
                const s = spans[c.span];
                if (!s || !(s[3] < m.starts.length && s[5] < m.starts.length)) continue;
                const start = m.starts[s[3]] + s[4];
                // (Of a table quoted, the cells that are other than they were: not the whole of it, which read as
                // a table selected that could not be let go.)
                if (c.parts) for (const [from, to] of c.parts) over(start + from, start + to, changed);
                else over(start, m.starts[s[5]] + s[6], changed);
            }
        }
        hued.forEach((of, hue) => { if (of.length > 0) CSS.highlights.set('soro-open-' + hue, new Highlight(...of)); else CSS.highlights.delete('soro-open-' + hue); });
        if (ranges.length > 0) CSS.highlights.set('soro-opens', new Highlight(...ranges)); else CSS.highlights.delete('soro-opens');
        if (changed.length > 0) CSS.highlights.set('soro-changed', new Highlight(...changed)); else CSS.highlights.delete('soro-changed');
    }

    // Letters selected here, in one text: told to the editor a moment after the selection stops changing.
    let selecting = 0, selectTold = '';
    document.addEventListener('selectionchange', () => {
        clearTimeout(selecting);
        selecting = setTimeout(() => {
            const selection = window.getSelection();
            if (!TextMap || !selection || selection.rangeCount === 0 || selection.isCollapsed) { selectTold = ''; return; }
            const range = selection.getRangeAt(0), common = range.commonAncestorContainer;
            const one = (common.nodeType === Node.ELEMENT_NODE ? common : common.parentElement)?.closest('.texts .text');
            if (!one || !one.dataset.map || one.dataset.line === '') return;
            const { m, letters } = drawnLetters(one);
            let low = Infinity, high = -1;
            for (const l of letters) {
                if (range.comparePoint(l.node, l.i) < 0 || range.comparePoint(l.node, l.i + 1) > 0 || m.shown[l.at] === '\n') continue;
                low = Math.min(low, l.at);
                high = Math.max(high, l.at);
            }
            const from = high < 0 ? null : TextMap.writtenAt(m, low, false), to = high < 0 ? null : TextMap.writtenAt(m, high + 1, true);
            if (!from || !to) return;
            const told = [one.dataset.line, from.line, from.ch, to.line, to.ch].join();
            if (told === selectTold) return;
            selectTold = told;
            // (What the editor had selected is no longer what is selected there: its mark here goes.)
            selectedInText = null;
            paintSelected(false);
            vscode.postMessage({ type: 'select', line: +one.dataset.line, fromLine: from.line, fromCh: from.ch, toLine: to.line, toCh: to.ch });
        }, 120);
    });

    // What is shown (`into`) is given the children of what was made anew (`from`), changing only what differs: the book is
    // calculated again at every key, and texts put in afresh each time flickered all over (a score, a table, the lines
    // laid out again). What has not changed stays as it is; an element of the same kind takes the attributes and the
    // children of the new one; anything else is put in its place. (A handler of an element kept stays: what it needs to
    // know of the moment is in the element's attributes, as a text's line is.)
    function same(into, from) {
        const now = [...into.childNodes], want = [...from.childNodes];
        want.forEach((w, i) => {
            const n = now[i];
            if (!n) into.append(w);
            else if (n.nodeType !== w.nodeType || n.nodeName !== w.nodeName || n.namespaceURI !== w.namespaceURI) n.replaceWith(w);
            else if (n.isEqualNode(w)) return;
            else if (n.nodeType !== Node.ELEMENT_NODE) n.nodeValue = w.nodeValue;
            else {
                for (const a of [...n.attributes]) if (!w.hasAttribute(a.name)) n.removeAttribute(a.name);
                for (const a of [...w.attributes]) if (n.getAttribute(a.name) !== a.value) n.setAttribute(a.name, a.value);
                same(n, w);
            }
        });
        for (const n of now.slice(want.length)) n.remove();
    }

    // The texts of the table (or the chart) that is shown: right over the tabs, under the text of the book, so that
    // the words stand together and the tabs lie on what they turn (the bars the grid is set by, and the grid). The
    // text of a page is the page itself: it stands where a table would, under the tabs.
    const tableTexts = el('div', 'texts of-table');
    tableTexts.hidden = true;
    tabsBar.before(tableTexts);
    // The line over the tabs is dragged, to give the title and the text of the book more of the frame, or less (down
    // to its title; up to where the grid keeps a few rows). Pressed twice, they have the height they had by
    // themselves. The height set stays while the preview is open.
    const headSplit = el0('div', 'headsplit');
    tabsBar.before(headSplit);
    headSplit.addEventListener('pointerdown', e => {
        if (e.button !== 0) return;
        headSplit.setPointerCapture(e.pointerId);
        headSplit.classList.add('held');
        const from = e.clientY, was = summary.getBoundingClientRect().height;
        // (From here on the height is the reader's: the frame is as tall as it was, and what stands in it is measured as
        // it stands in a frame of a given height, without the empty line a text has under it when the frame fits it.)
        summary.style.height = was + 'px';
        summary.classList.add('sized');
        // (Room is left under it: the tabs, the header of the grid and a few rows, or a strip of a chart.)
        // And no further down than what stands in it is tall: room under the text of the book is of no use.
        const most = Math.max(30, Math.min(window.innerHeight - summary.getBoundingClientRect().top - 190, headTall()));
        const move = m => {
            summary.classList.add('sized');
            summary.style.height = Math.max(30, Math.min(was + m.clientY - from, most)) + 'px';
            placeMenu();        // (a column's menu that is open goes with its header)
        };
        const done = () => {
            headSplit.classList.remove('held');
            headSplit.removeEventListener('pointermove', move);
            headSplit.removeEventListener('pointerup', done);
            headSplit.removeEventListener('pointercancel', done);
        };
        headSplit.addEventListener('pointermove', move);
        headSplit.addEventListener('pointerup', done);
        headSplit.addEventListener('pointercancel', done);
        e.preventDefault();
    });
    headSplit.addEventListener('dblclick', () => { summary.classList.remove('sized'); summary.style.height = ''; placeMenu(); });
    // How tall what stands over the tabs is, all of it (the title, what the book gets wrong, its text): the most the
    // line is dragged down to. And when the book comes to less than the height that was given it (a text made shorter),
    // the height is brought down to it.
    function headTall() {
        // (Asked of the frame itself, made as low as can be for the moment: it then says how much it holds.)
        // (Without its bar to scroll by, which would take from its width and break its lines otherwise.)
        const [was, scrolled] = [summary.style.height, summary.scrollTop];
        summary.style.overflow = 'hidden';
        summary.style.height = '0px';
        const tall = summary.scrollHeight + summary.offsetHeight - summary.clientHeight;
        summary.style.height = was;
        summary.style.overflow = '';
        summary.scrollTop = scrolled;
        return Math.ceil(tall);
    }
    function fitHead() {
        if (summary.classList.contains('sized') && parseFloat(summary.style.height) > headTall()) summary.style.height = headTall() + 'px';
    }
    // A chart a text quotes (`{{ NAME }}` in a page): the text comes with a line that names it, `chart: NAME`, and the
    // numbers it draws as a table under it (what one who reads the text without the preview is given). Here the two are
    // a place for the chart, and the chart is drawn in it, as on its own tab. (A finding of when things happened stood
    // in the page, and its picture on another tab. DESIGN.md §11.162.)
    const CHART_SAID = 'chart: ';
    function chartsOfTexts(made) {
        if (!book || !(book.charts || []).length) return;
        for (const said of [...made.querySelectorAll('p')]) {
            const name = said.firstElementChild;
            if (!name || name.tagName !== 'STRONG' || said.firstChild !== name || !(name.textContent || '').startsWith(CHART_SAID)) continue;
            const c = book.charts.find(c => c.name === name.textContent.slice(CHART_SAID.length));
            const numbers = said.nextElementSibling;
            if (!c || !numbers || numbers.tagName !== 'TABLE') continue;
            // (And the line after the numbers that says how many more there are.)
            const more = numbers.nextElementSibling;
            if (more && more.tagName === 'P' && more.childElementCount === 1 && more.firstElementChild.tagName === 'EM' && (more.textContent || '').startsWith('…')) more.remove();
            const place = el('div', 'page-chart');
            place.dataset.chart = c.name;
            numbers.remove();
            said.replaceWith(place);
        }
    }
    function drawChartsOfTexts() {
        for (const place of tableTexts.querySelectorAll('.page-chart')) {
            const c = book && (book.charts || []).find(c => c.name === place.dataset.chart);
            if (c) drawChartIn(place, c);
        }
    }
    // Drawn as the chart of a tab is, in that place: for as long as it is being drawn, it is the chart, as wide as it
    // is (not nearer or farther, which is of the chart's own tab).
    function drawChartIn(place, c) {
        const was = [chart, chartScale, chartAxis];
        chart = c;
        chartScale = null;
        chartInto = place;
        try { drawChartNow(); }
        finally { [chart, chartScale, chartAxis] = was; chartInto = null; }
        // (Its name goes to its tab: turned to its numbers there, nearer and farther.)
        const name = place.querySelector('.top .name');
        if (name) name.addEventListener('click', () => useChart(c));
    }
    new ResizeObserver(() => drawChartsOfTexts()).observe(tableTexts);

    function drawTexts() {
        const shown = !book ? null : page ? page.texts : chart ? chart.texts : (book.tables.find(t => t.name === table) || {}).texts;
        // (A page is its texts alone: they have the room the table would have.)
        tableTexts.classList.toggle('page', !!page);
        if (page) { if (tableTexts.previousElementSibling !== tabsBar) tabsBar.after(tableTexts); }
        else if (tableTexts.nextElementSibling !== headSplit) headSplit.before(tableTexts);
        tableTexts.hidden = !shown;
        // (The book is calculated again at every key: a text that is being read stays where it was scrolled to.)
        const scrolled = tableTexts.scrollTop;
        const made = shown ? textsOf(shown) : el('div', 'texts');
        chartsOfTexts(made);
        // Whose words they are: the name of the table (as its tab has it) stands over them, small. No line parts them
        // from the text of the book: the name says where the one ends and the other begins.
        if (shown && !page) {
            const of = el('div', 'whose' + (chart ? '' : (book.tables.find(t => t.name === table) || {}).pivot ? ' pivot' : ''), table || '');
            made.prepend(of);
        }
        liftQuoteRows();
        same(tableTexts, made);
        drawChartsOfTexts();
        // (The rows open under a number are put back under it, before the text is scrolled to where it was.)
        placeQuoteRows();
        tableTexts.scrollTop = scrolled;
        // (The letters are other letters now: what is selected in the book's text is marked on them anew.)
        paintSelected(false);
        slideHead(headGone);
    }

    // What stands over the tabs (the title of the book with its checks, what it gets wrong, its text, and the text of
    // the table) is folded away by a button at the right end of the tabs, and the grid takes its room; pressed again,
    // it comes back. (The wheel did this too, turned over it: a reader scrolling came to fold it without meaning to,
    // and the button was the handier of the two.)
    let headGone = 0, headFolded = false, headMarked = false, headTarget = null;        // (headTarget: where they are gliding to, or null at rest)
    const headFold = el('button', 'fold');
    headFold.type = 'button';
    headFold.addEventListener('click', () => glideHead(headMarked ? 0 : Infinity));
    const headTexts = () => [summary, tableTexts.hidden || page ? null : tableTexts].filter(Boolean);
    function slideHead(to) {
        const texts = headTexts(), tall = texts.map(t => t.getBoundingClientRect().height), all = tall.reduce((a, b) => a + b, 0);
        // (Folded away, they stay away when the book is calculated again or another tab has more of them.)
        headGone = headFolded && to === headGone ? all : Math.max(0, Math.min(to, all));
        headFolded = all > 0 && headGone >= all - 0.5;
        let left = headGone;
        texts.forEach((t, i) => {
            // (The text of a table is drawn at the zoom of the grid; the title of the book is not.)
            const scale = t === summary ? 1 : zoom, by = Math.min(left, tall[i]) / scale;
            left -= by * scale;
            t.style.marginTop = '';
            if (by) t.style.marginTop = (parseFloat(getComputedStyle(t).marginTop) || 0) - by + 'px';
            t.style.clipPath = by ? 'inset(' + by + 'px 0 0 0)' : '';
        });
        headFold.hidden = all === 0;
        headSplit.hidden = headGone > 0;        // (folded away, or on the way: nothing to drag)
        placeMenu();
        // The mark turns when they have come to rest, not when they set out: folded or unfolded, it says what is, and
        // the eye follows the slide first. (It turned at once on the way back, before anything had moved.)
        if (headTarget === null) headMarked = headFolded;
        headFold.innerHTML = '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="' + (headMarked ? 'M3 3l5 5 5-5M3 8l5 5 5-5' : 'M3 13l5-5 5 5M3 8l5-5 5 5')      /* (each from 3 to 13: in the middle of the 16) */ + '"/></svg>';
        headFold.title = say(headMarked ? 'unfoldTexts' : 'foldTexts');
        headFold.setAttribute('aria-expanded', String(!headMarked));
    }
    // They glide there over a few frames, so that the eye sees where they went.
    let headFrame = 0, headAt = 0;
    const headAll = () => headTexts().reduce((sum, t) => sum + t.getBoundingClientRect().height, 0);
    function glideHead(to) {
        headTarget = Math.max(0, Math.min(to, headAll()));
        if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) { const to = headTarget; headTarget = null; slideHead(to); return; }
        if (headFrame) return;
        headAt = performance.now();
        const step = now => {
            headFrame = 0;
            if (headTarget === null) return;
            const left = headTarget - headGone, part = 1 - Math.exp(-Math.max(now - headAt, 1) / 55);
            headAt = now;
            if (Math.abs(left) < 0.75) { const to = headTarget; headTarget = null; slideHead(to); return; }
            slideHead(headGone + left * part);
            headFrame = requestAnimationFrame(step);
        };
        headFrame = requestAnimationFrame(step);
    }


    // The tabs of a book: its pages first (what was found, which a reader opens the book for), wherever in the book
    // they are written; then its tables and its charts. Each in the order they are written in.
    function tabsOf() {
        if (!book) return [];
        return [...book.tables.map(t => ({ line: t.line, table: t })), ...(book.charts || []).map(c => ({ line: c.line, chart: c })), ...(book.pages || []).map(p => ({ line: p.line, page: p }))]
            .sort((a, b) => (a.page ? 0 : 1) - (b.page ? 0 : 1) || a.line - b.line);
    }

    // A page: a tab that is text alone. No grid under it.
    function usePage(p) {
        page = p;
        chart = null;
        where.hidden = true;
        chartBox.hidden = true;
        view.hidden = true;
        view.classList.remove('pivot');
        fieldsBar.hidden = true;
        filterBar.hidden = true;
        filterable = false;
        levels = vis = whereOf = null;
        canOpen = false;
        opened.clear();
        if (p.name !== table) vscode.postMessage({ type: 'tab', table: p.name });
        table = p.name;
        rows = columns = 0;
        header = widths = numbers = kinds = types = lines = formulas = [];
        totals = null;
        fresh();
        drawTabs();
        layout();
    }

    function drawTabs() {
        drawTexts();
        const all = tabsOf();
        tabs.hidden = all.length === 0 && !book;
        tabs.replaceChildren();
        // Before the first tab, where they do not all fit: a button for the list of them all (a book of fifty tables
        // showed eight of their tabs, and the page of what was found, written after them, stood where nobody scrolled
        // to). (Beside the tabs, not among them: held at the left of what scrolls, the tabs passed under it and to its
        // left, and its own words were lost among theirs.) Whether they fit is asked when they are laid out: fitTabs.
        tabsList.textContent = '≡ ' + all.length;
        tabsList.title = say('tabsAll', all.length);
        for (const one of all) {
            if (one.table) {
                const t = one.table;
                const tab = el('button', 'tab' + (t.name === table ? ' on' : '') + (t.pivot ? ' pivot' : ''));
                // (A pivot has its Σ, a pair its two ends; every other table a small grid, so that each tab says by its mark what it is.)
                if (!t.pivot) tab.append(markOf(t.pair ? TAB_MARKS.pair : TAB_MARKS.table));
                // (How many rows it has, marked when the data changed it since the reader looked: see changedOf.)
                const grown = changedOf('table', c => c.name === t.name);
                tab.append(el('span', 'name', t.name), el('span', 'rows' + (grown ? ' changed' : ''), t.rowCount.toLocaleString()));
                // Its file has changes that are not saved (typed here, or in the file's own grid): marked as an editor's tab is.
                if (t.changed) { const dot = el('span', 'unsaved', '●'); dot.title = say('unsaved'); tab.append(dot); }
                tab.title = [t.pivot ? 'pivot' : t.pair ? 'pair' : 'table', t.origin, t.note].filter(Boolean).join(' · ') + (grown ? '\n' + wasSaid(say('rowsNow', grown.was)) : '');
                tab.dataset.name = t.name;
                // (Its own line, and the lines of its columns and its texts: the cursor on one marks the tab. See paintLine.)
                tab.dataset.bookLines = [t.line, ...t.columns.map(c => c.line), ...(t.texts || []).map(x => x.line)].filter(Boolean).join();
                tab.dataset.bookHead = t.line;
                tab.addEventListener('click', () => { if (t.name !== table) useTable(t, false); });
                tab.addEventListener('dblclick', () => reveal(t.line));
                tabs.append(tab);
            } else if (one.chart) {
                const c = one.chart;
                const tab = el('button', 'tab chart' + (c.name === table ? ' on' : ''));
                // The mark of a chart: what it draws, so that among several charts the one wanted is found by its shape.
                tab.append(markOf(CHART_MARKS[CHART_FAMILY[c.kind] || 'bar']), el('span', 'name', c.name));
                // (What it draws, changed by the data since the reader looked: a dot, as on the rows of a table's tab.)
                const redrawn = changedOf('chart', x => x.name === c.name);
                if (redrawn) tab.append(el('span', 'rows changed', ''));
                tab.title = ['chart', c.source, c.note].filter(Boolean).join(' · ') + (redrawn ? '\n' + wasSaid(null) : '');
                tab.dataset.name = c.name;
                tab.dataset.bookLines = [c.line, ...(c.texts || []).map(x => x.line)].filter(Boolean).join();
                tab.dataset.bookHead = c.line;
                // Shown, a chart drawn in colors of its own (on a ground of its own): its tab in them too, one with it.
                if (c.name === table) lookOfTab(tab, c);
                tab.addEventListener('click', () => { if (c.name !== table) useChart(c); });
                tab.addEventListener('dblclick', () => reveal(c.line));
                tabs.append(tab);
            } else {
                const p = one.page;
                const tab = el('button', 'tab page' + (p.name === table ? ' on' : ''));
                tab.append(markOf(TAB_MARKS.page), el('span', 'name', p.title || p.name));
                tab.title = 'page';
                tab.dataset.name = p.name;
                tab.dataset.bookLines = p.line;
                tab.dataset.bookHead = p.line;
                tab.addEventListener('click', () => { if (p.name !== table) usePage(p); });
                tab.addEventListener('dblclick', () => reveal(p.line));
                tabs.append(tab);
            }
        }
        // After the last tab: a new table, by its name (a CSV file beside the book, read by a line of the book).
        if (book) {
            const add = el('button', 'tab-add', '+');
            add.title = say('newTable');
            add.addEventListener('click', () => askText(say('newTable'), say('newTableAbout'), '', name => { if (name.trim()) vscode.postMessage({ type: 'newTable', name }); }));
            tabs.append(add);
        }
        // (Beside the tabs, at their right, not over them: held at the right of what scrolls, it stood on the last tab,
        // which could not be scrolled out from under it.)
        if (headFold.parentNode !== tabsBar) tabsBar.append(headFold);
        // (The tab shown is in sight: chosen from the list, or of a book opened at one far along.)
        fitTabs();
        const on = tabs.querySelector('.tab.on');
        if (on && !tabsList.hidden) on.scrollIntoView({ block: 'nearest', inline: 'nearest' });
        paintLine(false);
    }

    // ---- every tab of the book, to go to one ----

    // The list under the button before the tabs: the pages first (what was found), then the tables, the pivots and the
    // charts, each in the order of the book; a box over it to find one by its name. One chosen is shown, and its tab
    // brought into sight. (As the list of the files a book reads: DESIGN.md §11.80, §11.150.)
    // The button is there when the tabs do not all fit the width of the pane, and not when they do: by how many they
    // were (more than eight), seven tabs of long names in a narrow pane had none, and nine short ones in a wide pane
    // had one. Asked with the button away (its room is the tabs' then), each time the tabs are made and the pane is
    // made wider or narrower. DESIGN.md §11.150.
    function fitTabs() {
        const was = tabsList.hidden;
        tabsList.hidden = true;
        const over = !tabs.hidden && tabs.childElementCount > 1 && tabs.scrollWidth > tabs.clientWidth + 1;
        tabsList.hidden = !over;
        if (!over && !was && !tabsMenu.hidden) closeTabs();
    }
    new ResizeObserver(() => fitTabs()).observe(tabs);
    const tabsMenu = el0('div', 'tabsMenu');
    tabsMenu.hidden = true;
    tabsMenu.tabIndex = -1;
    document.body.append(tabsMenu);
    const tabsList = el('button', 'tab-list');
    tabsList.type = 'button';
    tabsList.hidden = true;
    tabsBar.prepend(tabsList);
    // (A button that stays pressed while its list is open, and is let up when it closes: pressed again, it closes it.)
    const closeTabs = () => { tabsMenu.hidden = true; tabsList.classList.remove('on'); tabsList.setAttribute('aria-expanded', 'false'); };
    tabsList.setAttribute('aria-haspopup', 'listbox');
    tabsList.setAttribute('aria-expanded', 'false');
    tabsList.addEventListener('click', e => { e.stopPropagation(); if (tabsMenu.hidden) showTabs(); else closeTabs(); });
    document.addEventListener('mousedown', e => { if (!tabsMenu.hidden && !tabsMenu.contains(e.target) && e.target !== tabsList) closeTabs(); }, true);
    function showTabs() {
        const all = tabsOf();
        const kinds = [['tabsPages', one => one.page], ['tabsTables', one => one.table && !one.table.pivot], ['tabsPivots', one => one.table && one.table.pivot], ['tabsCharts', one => one.chart]];
        const open = one => {
            closeTabs();
            if (one.table) { if (one.table.name !== table) useTable(one.table, false); else drawTabs(); }
            else if (one.chart) { if (one.chart.name !== table) useChart(one.chart); else drawTabs(); }
            else if (one.page.name !== table) usePage(one.page); else drawTabs();
        };
        tabsMenu.replaceChildren();
        const find = el('input', 'find');
        find.placeholder = say('tabsFilter');
        find.spellcheck = false;
        const list = el('div', 'list'), none = el('div', 'none', say('tabsNone'));
        none.hidden = true;
        const items = [];
        for (const [word, of] of kinds) {
            const those = all.filter(of);
            if (those.length === 0) continue;
            const head = el('div', 'group', say(word) + ' (' + those.length + ')');
            list.append(head);
            for (const one of those) {
                const name = (one.table || one.chart || one.page).name;
                // (A page by its title, where it says one: `page NAME "TITLE"`.)
                const item = el('div', 'item' + (name === table ? ' here' : ''), one.page && one.page.title || name);
                if (one.table) item.append(el('span', 'rows', one.table.rowCount.toLocaleString()));
                item.title = name;
                item.addEventListener('click', () => open(one));
                item.addEventListener('mousemove', () => mark(items.findIndex(it => it.item === item)));
                list.append(item);
                items.push({ item, head, name: name.toLowerCase(), one });
            }
        }
        tabsMenu.append(find, list, none);
        let at = -1;
        const shown = () => items.filter(it => !it.item.hidden);
        function mark(i) {
            at = i;
            items.forEach((it, k) => it.item.classList.toggle('on', k === i));
            if (i >= 0) items[i].item.scrollIntoView({ block: 'nearest' });
        }
        const narrow = () => {
            const q = find.value.trim().toLowerCase();
            for (const it of items) it.item.hidden = q !== '' && !it.name.includes(q);
            list.querySelectorAll('.group').forEach(head => { head.hidden = !items.some(it => it.head === head && !it.item.hidden); });
            none.hidden = shown().length > 0;
            // (The tab shown first, where it is among them: the list opens at where the reader is.)
            const first = (q === '' && shown().find(it => it.item.classList.contains('here'))) || shown()[0];
            mark(first ? items.indexOf(first) : -1);
        };
        find.addEventListener('input', narrow);
        tabsMenu.onkeydown = e => {
            const seen = shown(), now = seen.indexOf(items[at]);
            if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
                const next = seen[Math.max(0, Math.min(seen.length - 1, now + (e.key === 'ArrowDown' ? 1 : -1)))];
                if (next) mark(items.indexOf(next));
                e.preventDefault();
            } else if (e.key === 'Enter') { if (at >= 0 && !items[at].item.hidden) open(items[at].one); e.preventDefault(); }
            else if (e.key === 'Escape') { closeTabs(); tabsList.focus(); e.preventDefault(); }
            e.stopPropagation();
        };
        tabsMenu.hidden = false;
        tabsList.classList.add('on');
        tabsList.setAttribute('aria-expanded', 'true');
        const box = tabsList.getBoundingClientRect();
        tabsMenu.style.top = box.bottom + 2 + 'px';
        tabsMenu.style.left = Math.max(4, Math.min(box.left, document.documentElement.clientWidth - tabsMenu.offsetWidth - 4)) + 'px';
        narrow();
        find.focus();
    }

    // ---- a chart ----
    //
    // A chart of a book: bars or lines over the rows of a table. Under it, the same numbers as a
    // table (the grid), so that nothing is told by the picture alone.

    const chartBox = el0('div', 'chart');
    chartBox.hidden = true;
    view.parentNode.before(chartBox);
    const chartTip = el0('div', 'charttip');
    chartTip.hidden = true;
    document.body.append(chartTip);
    const MOST_SERIES = 8;        // one hue each, in a fixed order; a ninth would be a hue made up

    // What a chart is drawn in, and how: two things apart, any colors with any style (as Kakiwari has its colors apart
    // from its theme). The colors are Kakiwari's presets, by their names and their values: each its ground, its text,
    // and five for the series (its emphasis first), so that a chart here and a slide there are of the same colors. A
    // chart in one of them is drawn on that ground, as a slide is, whatever the editor's; `standard` is Soro's own
    // eight, on the editor's ground.
    const CHART_COLORS = ['standard', 'paper', 'field', 'classic', 'calm', 'vivid', 'ocean', 'slate', 'dusk', 'sakura', 'ember', 'night', 'ink'];
    const CHART_PALETTES = {
        paper: ['#F5F2EA', '#1F1D1A', '#C0502A', '#3E6E9E', '#5F8A3E', '#E8B33F', '#E07B2E'],
        field: ['#EEF1EC', '#16231C', '#2A7A5E', '#3B78A8', '#E08A35', '#C9503F', '#EBC43F'],
        classic: ['#FAFAF8', '#1C1C1C', '#3976CB', '#F58C2B', '#3E9C54', '#E04A3F', '#F7C631'],
        calm: ['#F4F3EF', '#2A2A28', '#597795', '#D9A06A', '#7BA582', '#C97570', '#6AAAA5'],
        vivid: ['#FFFFFF', '#111418', '#2270F0', '#FF7A1A', '#19A84B', '#FF3B2F', '#FFD21F'],
        ocean: ['#F1F5F8', '#102230', '#1F5F8B', '#2A9D8F', '#E9C46A', '#F4A261', '#E06548'],
        slate: ['#F6F7F9', '#1B2430', '#2B4C7E', '#3E8E8A', '#D08C3E', '#6E8B3D', '#A8473F'],
        dusk: ['#F7F1EC', '#2B1F24', '#8E3B66', '#E0742C', '#D9A93A', '#4A6FA5', '#C2453B'],
        sakura: ['#FBF6F7', '#2E2328', '#B3446C', '#7FA7D9', '#9CC5A1', '#F2C46D', '#B79AD6'],
        ember: ['#1A1412', '#F1E8E2', '#F28C38', '#F5C451', '#E25F4F', '#7FB3D5', '#9ACD7E'],
        night: ['#0F1726', '#E6ECF5', '#4FC3F7', '#F7B955', '#7EE0B5', '#FF7A85', '#FFE066'],
        ink: ['#15181D', '#ECE9E2', '#F0A43A', '#5B9BE6', '#5CC08A', '#EF6B5B', '#F2D04A'],
    };
    // The shapes: how round a bar ends and how thick it may be, how thick a line is and what marks its points, whether
    // it curves, whether lines are drawn across, how deep an area is filled, how wide the hole of a pie is.
    const CHART_STYLES = ['standard', 'soft', 'sharp', 'fine'];
    const CHART_SHAPES = {
        standard: { round: 4, bar: 24, line: 2, dots: 'round', curve: false, grid: true, area: 0.18, hole: 0 },
        soft: { round: 99, bar: 34, line: 3, dots: 'none', curve: true, grid: false, area: 0.3, hole: 0.58 },
        sharp: { round: 0, bar: 28, line: 2.5, dots: 'square', curve: false, grid: true, area: 0.34, hole: 0 },
        fine: { round: 0, bar: 12, line: 1.5, dots: 'last', curve: false, grid: false, area: 0.12, hole: 0 },
    };
    const mostSeries = c => CHART_PALETTES[c.colors] ? 5 : MOST_SERIES;       // (a set of Kakiwari's has five)
    let chartInto = null;             // a place in a page a chart is being drawn in, while it is (else its own frame, chartBox)
    const LOOK_VARS = ['--s1', '--s2', '--s3', '--s4', '--s5', '--s6', '--s7', '--s8', '--soft', '--line', '--vscode-editor-background', '--vscode-editor-foreground', '--head'];
    function applyLook(c) {
        const chartIn = chartInto || chartBox;
        const set = CHART_PALETTES[c.colors];
        for (const on of [chartIn, chartTip]) {
            for (const name of LOOK_VARS) on.style.removeProperty(name);
            on.classList.toggle('own-ground', !!set);
            if (!set) continue;
            const [ground, text] = set;
            set.slice(2).forEach((hue, i) => on.style.setProperty('--s' + (i + 1), hue));
            on.style.setProperty('--vscode-editor-background', ground);
            on.style.setProperty('--vscode-editor-foreground', text);
            // (As Kakiwari makes them from the two: what is said beside, and the rules.)
            on.style.setProperty('--soft', `color-mix(in srgb, ${text} 62%, ${ground})`);
            on.style.setProperty('--line', `color-mix(in srgb, ${text} 14%, ${ground})`);
            on.style.setProperty('--head', `color-mix(in srgb, ${text} 6%, ${ground})`);
        }
    }

    // The tab of the chart shown, in the ground, the text and the rules the chart is drawn in (see applyLook). A chart
    // in the editor's colors, or a tab not shown, is left as every tab is.
    function lookOfTab(tab, c) {
        const set = CHART_PALETTES[c.colors];
        if (!set) return;
        const [ground, text] = set;
        tab.classList.add('own-ground');
        tab.style.setProperty('--vscode-editor-background', ground);
        tab.style.setProperty('--vscode-editor-foreground', text);
        tab.style.setProperty('--soft', `color-mix(in srgb, ${text} 62%, ${ground})`);
        tab.style.setProperty('--line', `color-mix(in srgb, ${text} 14%, ${ground})`);
    }

    function useChart(c) {
        chart = c;
        page = null;
        where.hidden = true;
        view.hidden = false;
        tableStripes = null;
        shade();
        view.classList.remove('pivot');
        fieldsBar.hidden = true;
        filterable = false;
        levels = vis = whereOf = null;
        canOpen = false;
        opened.clear();
        if (c.name !== table) vscode.postMessage({ type: 'tab', table: c.name });
        table = c.name;
        const show = n => n === null || n === undefined ? '' : n.toLocaleString(undefined, { maximumFractionDigits: 4 });
        rows = c.categories.length;
        columns = 1 + c.series.length;
        header = [c.x].concat(c.series.map(s => s.name));
        numbers = header.map((_, i) => i > 0);
        kinds = header.map((_, i) => i > 0 ? 'cell' : 'key');
        types = header.map(() => null);
        lines = header.map(() => c.line);
        formulas = header.map(() => '');
        totals = null;
        const letters = text => [...String(text)].reduce((n, letter) => n + (letter.charCodeAt(0) > 0xFF ? 2 : 1), 0);
        fresh();
        // The grid of the chart is the chart's own numbers: they are here already, and are not asked for.
        c.categories.forEach((name, i) => cache.set(i, { line: i + 1, cells: [name].concat(c.series.map(s => show(s.values[i]))) }));
        for (let page = 0; page <= Math.floor(rows / PAGE); page++) asked.add(page);
        widths = header.map((name, i) => pixels(Math.max(letters(name), ...c.categories.slice(0, 50).map((_, r) => letters(cache.get(r).cells[i])))));
        chartBox.hidden = false;
        chartBox.classList.toggle('numbers', chartAsNumbers.has(c.name));
        drawTabs();
        layout();
        drawChart();
    }

    new ResizeObserver(() => { if (chart) drawChart(); }).observe(chartBox);

    // A chart is shown as itself, over the whole of the preview, or as the numbers it draws (the grid): the reader
    // turns from the one to the other at its head, so that nothing is told by the picture alone. Both at once are two
    // previews side by side, laid out as the editor lays them out. (Which was chosen is kept for each chart, as long as
    // the preview is open.)
    const chartAsNumbers = new Set();
    function showChartAs(numbers) {
        if (!chart) return;
        if (numbers) chartAsNumbers.add(chart.name); else chartAsNumbers.delete(chart.name);
        chartBox.classList.toggle('numbers', numbers);
        drawChart();
        if (numbers) { layout(); view.focus(); }
    }

    // Of a straight line through [x, y] points (a fit's): the pieces past the first and the last of them, out to the ends
    // of the bottom, as far as the side holds them. As Soro.Charts/ChartPicture.cs (Beyond) has it.
    function beyond(points, from, to, low, high) {
        const pieces = [];
        if (points.length === 0) return pieces;
        const first = points.reduce((a, p) => p[0] < a[0] ? p : a), last = points.reduce((a, p) => p[0] > a[0] ? p : a);
        if (last[0] <= first[0]) return pieces;
        const slope = (last[1] - first[1]) / (last[0] - first[0]);
        const on = x => first[1] + slope * (x - first[0]);
        let inFrom = -Infinity, inTo = Infinity;
        if (slope === 0) { if (first[1] < low || first[1] > high) return pieces; }
        else {
            const a = first[0] + (low - first[1]) / slope, b = first[0] + (high - first[1]) / slope;
            [inFrom, inTo] = [Math.min(a, b), Math.max(a, b)];
        }
        const piece = (a, b) => {
            [a, b] = [Math.max(a, inFrom), Math.min(b, inTo)];
            if (b - a > (to - from) * 1e-9) pieces.push([a, on(a), b, on(b)]);
        };
        if (from < first[0]) piece(from, first[0]);
        if (to > last[0]) piece(last[0], to);
        return pieces;
    }

    // The marks of an axis in powers of ten (`xlog`, `ylog`): each power (1, 10, 100), every second or more where they
    // are many; within one power, 1, 2 and 5 times it, or every whole one where those are fewer than four. As
    // ChartPicture.LogTicks: the two are kept alike. DESIGN.md §11.243.
    function logTicks(low, high) {
        if (!(low > 0)) low = high > 0 ? high / 10 : 1;
        if (high < low) high = low;
        let from = Math.floor(Math.log10(low) + 1e-9), to = Math.ceil(Math.log10(high) - 1e-9);
        if (to === from) to++;
        if (to - from >= 2) {
            const step = Math.ceil((to - from) / 8);
            from = Math.floor(from / step) * step;
            const powers = [];
            for (let p = from; ; p += step) { powers.push(Number(`1e${p}`)); if (p >= to) break; }
            return powers;
        }
        for (const times of [[1, 2, 5], [1, 2, 3, 4, 5, 6, 7, 8, 9]]) {
            const marks = [];
            for (let p = from; p <= to; p++) for (const m of times) marks.push(Number(`${m}e${p}`));
            // (From the mark at or under the least to the one at or over the most.)
            let first = -1, last = -1;
            marks.forEach((v, i) => { if (v <= low * (1 + 1e-9)) first = i; if (last < 0 && v >= high * (1 - 1e-9)) last = i; });
            const kept = marks.slice(Math.max(first, 0), (last < 0 ? marks.length - 1 : last) + 1);
            if (kept.length >= 4 || times.length === 9) return kept;
        }
        return [low, high];
    }

    // Steps of 1, 2 or 5 times a power of ten that cover the numbers, about five of them.
    // (`whole`: of counts, no step under 1: a histogram of a few rows was marked 0.5, 1.5. As ChartPicture.TicksOver.)
    function ticksOver(low, high, whole) {
        if (low === high) { high = low + 1; }
        const rough = (high - low) / 5, power = Math.pow(10, Math.floor(Math.log10(rough)));
        const step = Math.max([1, 2, 5, 10].map(m => m * power).find(s => s >= rough), whole ? 1 : 0);
        const first = Math.floor(low / step) * step, ticks = [];
        for (let v = first; v < high + step * 0.999; v += step) ticks.push(Math.round(v / step) * step);
        return ticks;
    }

    // Steps of time along the bottom (the server's Chart.Time), about five of them from the first place to the last: of
    // minutes, hours, days, weeks (from Mondays), months or years, each named as a time is. A place is a day from
    // 0001-01-01 (a time a part of its day), or a month from the year 0. As ChartPicture.TimeTicks: the two are kept
    // alike. DESIGN.md §11.241.
    function timeTicks(low, high, time) {
        const ticks = [], months = [1, 2, 3, 6, 12, 24, 60, 120, 240, 600, 1200];
        const pad = (v, w) => String(v).padStart(w, '0');
        const month = m => `${pad(Math.floor(m / 12), 4)}-${pad(m % 12 + 1, 2)}`, year = m => String(Math.floor(m / 12));
        if (time === 'month') {
            const rough = Math.max((high - low) / 5, 1), step = months.find(s => s >= rough) || months[months.length - 1];
            for (let m = Math.ceil(low / step) * step; m <= high + 1e-9; m += step) ticks.push([m, step >= 12 ? year(m) : month(m)]);
            return ticks;
        }
        // (Day 0 is 0001-01-01; 719162 days on is 1970-01-01, where a Date counts from.)
        const whole = day => new Date(Math.round((day - 719162) * 86400000));
        const span = high - low, roughDays = span / 5;
        if (roughDays <= 14) {
            const minutes = [1, 2, 5, 10, 15, 30, 60, 120, 180, 360, 720, 1440, 2880, 10080, 20160];
            const step = minutes.find(s => s >= roughDays * 1440) || minutes[minutes.length - 1];
            const clock = step < 1440, years = whole(low).getUTCFullYear() !== whole(high).getUTCFullYear();
            for (let k = Math.ceil(low * 1440 / step - 1e-9); k * step <= high * 1440 + 1e-6; k++) {
                const at = new Date((k * step - 719162 * 1440) * 60000);
                const md = `${pad(at.getUTCMonth() + 1, 2)}-${pad(at.getUTCDate(), 2)}`, hm = `${pad(at.getUTCHours(), 2)}:${pad(at.getUTCMinutes(), 2)}`;
                ticks.push([k * step / 1440, clock ? (span > 1 ? `${md} ${hm}` : hm) : years ? `${pad(at.getUTCFullYear(), 4)}-${md}` : md]);
            }
            return ticks;
        }
        const rough = roughDays / 30.44, step = months.find(s => s >= rough) || months[months.length - 1];
        const first = whole(low);
        for (let m = Math.ceil((first.getUTCFullYear() * 12 + first.getUTCMonth()) / step) * step; ; m += step) {
            const at = Date.UTC(Math.floor(m / 12), m % 12, 1) / 86400000 + 719162;
            if (at > high + 1e-9) break;
            if (at >= low - 1e-9) ticks.push([at, step >= 12 ? year(m) : month(m)]);
        }
        return ticks;
    }

    // Drawn anew (a book calculated again, the frame made larger): as near as the reader had it (DESIGN.md §11.67).
    function drawChart() {
        // (Bars lying, scrolled: where they were scrolled to, after it is drawn anew, as when it is dragged.)
        const was = chartBox.querySelector('.across'), scrolled = was ? was.scrollTop : 0;
        drawChartNow();
        const across = chartBox.querySelector('.across');
        if (across && scrolled) across.scrollTop = scrolled;
        chartBox.classList.toggle('pannable', !!(scaled() && scaled().k > 1 && !chartAxis?.down || across && across.scrollHeight > across.clientHeight));
    }

    // ---- a chart nearer and farther ----

    // A chart standing up (bars, lines, areas) is looked at nearer across alone: its rows spread wider than the frame, the
    // numbers up the side as they were. `chartScale` is how much wider and how far it is slid; `chartAxis` where the plot
    // is in the drawing last drawn.
    let chartScale = null;            // { name, k, off }: k times as wide, slid by off (of the wider plot's pixels)
    let chartAxis = null;             // { name, root, left, plotW, n }
    function scaled() { return chartScale && chart && chartScale.name === chart.name ? chartScale : null; }
    // Ctrl and the wheel over a chart standing up: wider or narrower across, what is under the pointer staying under it.
    // Narrower than the frame it is not: the whole is in it as it is drawn by itself. Wider, only until every name along
    // the bottom fits beside the next and a bar is a finger wide (`need`, of a row): no wider is of use, and a chart
    // whose names fit already is not made wider at all (DESIGN.md §11.74).
    function scaleChart(nearer, e) {
        const a = chartAxis;
        if (!a || !a.root || !chart || a.name !== chart.name || !a.root.isConnected) return false;
        if (a.down) return scaleDown(a, nearer, e);
        const was = scaled() || { k: 1, off: 0 };
        const most = Math.max(1, a.n * a.need / a.plotW);
        let k = Math.min(Math.max(was.k * (nearer ? 1.1 : 1 / 1.1), 1), most);
        if (k < 1.04) k = 1;
        if (k === was.k) return true;
        const px = Math.min(Math.max(drawingPoint(a.root, e).x - a.left, 0), a.plotW);
        const part = (px + was.off) / (a.plotW * was.k);
        chartScale = k === 1 ? null : { name: chart.name, k, off: Math.min(Math.max(part * a.plotW * k - px, 0), a.plotW * (k - 1)) };
        chartTip.hidden = true;
        drawChart();
        showMessage(Math.round(k * 100) + '%', false);
        return true;
    }
    // Bars lying: shorter down, to see the whole, the row under the pointer staying under it (the frame scrolled to keep
    // it there). As drawn by itself each row is as thick as it is read at: no thicker. Thinner, down to all the rows in
    // the frame, the bars thinner with them and the names on one another if they must (DESIGN.md §11.74).
    function scaleDown(a, nearer, e) {
        const was = scaled() || { k: 1 };
        const least = Math.min(1, a.room / (a.n * a.base));
        let k = Math.min(Math.max(was.k * (nearer ? 1.1 : 1 / 1.1), least), 1);
        if (k > 0.96) k = 1;
        else if (k < least * 1.04) k = least;
        if (k === was.k) return true;
        const y = drawingPoint(a.root, e).y, part = (y - a.topGap) / (a.n * a.band);
        const across = chartBox.querySelector('.across'), scrolled = across ? across.scrollTop : 0;
        chartScale = k === 1 ? null : { name: chart.name, k, off: 0 };
        chartTip.hidden = true;
        drawChart();
        const now = chartBox.querySelector('.across');
        if (now && chartAxis && chartAxis.down) now.scrollTop = scrolled + (a.topGap + part * a.n * chartAxis.band) - y;
        showMessage(Math.round(k * 100) + '%', false);
        return true;
    }
    // Held and moved, a chart goes with the hand: wider than the frame, across; bars lying that are more than the frame
    // holds, up and down (DESIGN.md §11.67).
    let chartDrag = null, chartFrame = 0;
    chartBox.addEventListener('mousedown', e => {
        if (e.button !== 0 || !chart || chartBox.classList.contains('numbers') || !e.target.closest || !e.target.closest('svg')) return;
        const across = chartBox.querySelector('.across');
        chartDrag = { x: e.clientX, y: e.clientY, moved: false, scale: scaled() ? { ...chartScale } : null, scrollTop: across ? across.scrollTop : 0 };
        e.preventDefault();
    });
    window.addEventListener('mousemove', e => {
        const d = chartDrag;
        if (!d) return;
        const dx = e.clientX - d.x, dy = e.clientY - d.y;
        if (!d.moved && Math.abs(dx) + Math.abs(dy) < 3) return;
        d.moved = true;
        chartTip.hidden = true;
        chartBox.classList.add('held');
        const a = chartAxis, across = chartBox.querySelector('.across');
        if (across) across.scrollTop = d.scrollTop - dy;
        if (d.scale && a && a.root && !a.down && chart && a.name === chart.name) {
            // The rows go with the hand: dragged to the left, the later ones come into the frame.
            const per = a.root.width.baseVal.value / a.root.getBoundingClientRect().width;
            chartScale = { name: chart.name, k: d.scale.k, off: Math.min(Math.max(d.scale.off - dx * per, 0), a.plotW * (d.scale.k - 1)) };
            if (!chartFrame) chartFrame = requestAnimationFrame(() => { chartFrame = 0; drawChart(); });
        }
    });
    window.addEventListener('mouseup', () => { if (chartDrag) { chartDrag = null; chartBox.classList.remove('held'); } });

    // A place of the pointer in the places of a drawing, however near it is looked at.
    function drawingPoint(root, e) { return new DOMPoint(e.clientX, e.clientY).matrixTransform(root.getScreenCTM().inverse()); }

    function drawChartNow() {
        // (Where it is drawn: the frame of the chart's own tab, or a place in a page that quotes it. See drawChartIn.)
        const chartIn = chartInto || chartBox;
        const c = chart, NS = 'http://www.w3.org/2000/svg';
        const svg = (tag, attrs, text) => {
            const node = document.createElementNS(NS, tag);
            for (const key in attrs) node.setAttribute(key, attrs[key]);
            if (text !== undefined) node.textContent = text;
            return node;
        };
        chartTip.hidden = true;
        chartIn.replaceChildren();
        const most = mostSeries(c), shape = CHART_SHAPES[c.style] || CHART_SHAPES.standard;
        applyLook(c);
        const n = c.categories.length;
        const lined = c.kind === 'line' || c.kind === 'area' || c.kind === 'scatter', stacked = c.kind === 'stack', scatter = c.kind === 'scatter';
        // Lines and points over a column of numbers: each place where its number is (the server's Chart.Places). A row
        // without one has no place, and is not drawn. (As Soro.Charts/ChartPicture.cs draws it: the two are kept alike.)
        // (In powers of ten 0 and less have no place, and are not drawn: the book says how many. DESIGN.md §11.243.)
        const given = lined && Array.isArray(c.places) && c.places.length === n ? c.places : null;
        const places = given && c.xLog ? given.map(p => p > 0 ? p : null) : given;
        const none = v => v === null || v === undefined;
        const series = c.series.slice(0, most).map(s => places ? { name: s.name, values: s.values.map((v, i) => none(places[i]) ? null : v) } : s)
            .map(s => c.yLog ? { name: s.name, values: s.values.map(v => v > 0 ? v : null) } : s);
        // How far a value may be off (`error`): a bar through it, from value − error to value + error.
        const offBy = (k, i) => { const e = Array.isArray(c.errors) && c.errors[k] ? c.errors[k][i] : null; return e > 0 ? e : null; };
        // (Of a scatter, which of its series is a line and which its points: the mark beside its name says it.)
        const asLine = name => scatter ? (c.lined || []).includes(name) : lined;

        // The name (or what the chart says in its place), and what the numbers are of.
        const top = el('div', 'top');
        // (The unit beside the name, but where the side says it: ylabel "T² / s²". As Soro.Charts draws it.)
        top.append(el('span', 'name', c.title || c.name), el('span', 'about', [c.yLabel ? null : c.unit, c.note].filter(Boolean).join(' · ')));
        // More than one series: a legend, always (the color alone names nothing). One series: the name says it.
        if (series.length > 1) {
            const legend = el('span', 'legend');
            series.forEach((s, i) => {
                const key = el('span', 'key');
                key.append(el('i', 's' + (i + 1) + (asLine(s.name) ? ' line' : scatter ? ' point' : '')), s.name);
                legend.append(key);
            });
            if (c.series.length > most) legend.append(el('span', 'more', `+${c.series.length - most}`));
            top.append(legend);
        }
        // The kinds a chart can be, each by its mark: pressed, the book's line is written anew (`bar` to `line`), and the
        // chart is drawn as that. So a reader sees what there is to choose from without knowing the words.
        // (A kind the chart cannot be is shown, and says why, but not pressed: a pie of two columns was refused by the book,
        // SR233, and the chart was gone.)
        const kindsBar = el('span', 'kinds');
        for (const kind of CHART_KINDS) {
            const one = el('button', kind === c.kind ? 'on' : '');
            one.type = 'button';
            one.innerHTML = CHART_MARKS[CHART_FAMILY[kind] || 'bar'];
            one.title = say('kindTurn', say('kind_' + kind));
            if (!canBe(c, kind)) {
                one.disabled = true;
                one.title = say('pieOfOne', c.series.length, c.series.map(s => s.name).join(', '));
            }
            one.setAttribute('aria-label', say('kind_' + kind));
            one.setAttribute('aria-pressed', String(kind === c.kind));
            one.addEventListener('click', () => { if (kind !== c.kind) vscode.postMessage({ type: 'chartSet', chart: c.name, kind }); });
            kindsBar.append(one);
        }
        top.append(kindsBar);
        // The colors and the style: chosen from the sets there are, and written into the book (the chart's own line when
        // it has one, else the book's: every chart of the book is then of them).
        for (const [what, names, now, why] of [['colors', CHART_COLORS, c.colors || 'standard', 'lookColors'], ['style', CHART_STYLES, c.style || 'standard', 'lookStyle']]) {
            const choose = el('select', 'look ' + what);
            choose.title = say(why);
            for (const name of names) {
                const one = el('option', '', name);
                one.value = name;
                one.selected = name === now;
                choose.append(one);
            }
            choose.addEventListener('change', () => vscode.postMessage({ type: 'chartLook', chart: c.name, what, name: choose.value }));
            top.append(choose);
        }
        // Which of the two is shown, and the other to turn to.
        const numbersShown = chartIn.classList.contains('numbers');
        const turn = el('span', 'turn');
        for (const [key, why, numbers] of [['asChart', 'asChartWhy', false], ['asNumbers', 'asNumbersWhy', true]]) {
            const one = el('button', numbers === numbersShown ? 'on' : '', say(key));
            one.type = 'button';
            one.title = say(why);
            one.setAttribute('aria-pressed', String(numbers === numbersShown));
            one.addEventListener('click', () => { if (numbers !== numbersShown) showChartAs(numbers); });
            turn.append(one);
        }
        top.append(turn);
        chartIn.append(top);
        if (numbersShown) return;
        const width = chartIn.clientWidth, height = chartIn.clientHeight - top.offsetHeight;
        if (width < 120 || height < 80 || n === 0) return;
        if (c.kind === 'pie') { drawPie(c, svg, width, height); return; }

        const all = series.flatMap((s, k) => s.values.flatMap((v, i) => none(v) ? [] : offBy(k, i) ? [v - offBy(k, i), v + offBy(k, i)] : [v]))
            .filter(v => !c.yLog || v > 0);
        let low = Math.min(0, ...all), high = Math.max(0, ...all);
        // Bars stand on zero. Lines need not: when they are all far from it, the axis starts near them.
        // (An area is how much: it stands on zero as bars do. Bars stacked reach as high as their parts come to.)
        if ((c.kind === 'line' || scatter) && all.length > 0 && Math.min(...all) > 0 && Math.min(...all) > Math.max(...all) * 0.6) low = Math.min(...all);
        if (stacked) {
            const sums = sign => c.categories.map((_, i) => series.reduce((sum, s) => sum + (sign * (s.values[i] || 0) > 0 ? s.values[i] : 0), 0));
            [low, high] = [Math.min(0, ...sums(-1)), Math.max(0, ...sums(1))];
        }
        // (`ymin 0`: the side begins there at most. As the picture draws it: Soro.Charts/ChartPicture.cs.)
        if (c.yMin !== null && c.yMin !== undefined) low = Math.min(low, c.yMin);
        // (`ylog`: in powers of ten, from the least above 0.)
        if (c.yLog) [low, high] = [Math.min(all.length ? Math.min(...all) : 1, c.yMin > 0 ? c.yMin : Infinity), all.length ? Math.max(...all) : 10];
        const ticks = c.yLog ? logTicks(low, high) : ticksOver(low, high, c.kind === 'hist');
        [low, high] = [ticks[0], ticks[ticks.length - 1]];
        const compact = Math.max(Math.abs(low), Math.abs(high)) >= 10000;
        const tick = v => compact ? v.toLocaleString(undefined, { notation: 'compact', maximumFractionDigits: 1 }) : v.toLocaleString(undefined, { maximumFractionDigits: 4 });
        const full = v => v.toLocaleString(undefined, { maximumFractionDigits: 4 }) + (c.unit ? ' ' + c.unit : '');

        const measure = document.createElement('canvas').getContext('2d');
        measure.font = getComputedStyle(chartIn).font;
        const wide = text => measure.measureText(text).width;
        if (c.kind === 'barh') { chartAxis = null; drawAcross(c, svg, series, ticks, low, high, tick, full, wide, width, height); return; }
        // A name at the end of each line, when the lines are few and end apart: read without looking to the legend.
        const ends = lined && (!places || c.time) && !scatter && series.length <= 4 ? series.map(s => {
            let last = n - 1;
            while (last >= 0 && (s.values[last] === null || s.values[last] === undefined)) last--;
            return last;
        }) : [];
        // What the bottom and the side are of, in words: as the chart says, and of a column of numbers its name.
        const xLabel = c.xLabel || (places && !c.time ? c.x : null), yLabel = c.yLabel || null;
        const left = Math.max(...ticks.map(v => wide(tick(v)))) + 14, bottom = 26 + (xLabel ? 18 : 0), topGap = 14 + (yLabel ? 18 : 0);
        // Along a column of numbers: from its least to its most. Few of them: each named where it is. Many: steps, as up the side.
        const there = places ? [...new Set(places.filter(p => p !== null && p !== undefined))].sort((a, b) => a - b) : [];
        // (`xmin 0`: the bottom begins there at most, in steps, where 0 is marked too.)
        const hasXMin = c.xMin !== null && c.xMin !== undefined;
        // (Along time: from the first to the last, marked in steps of time. DESIGN.md §11.241.)
        const times = c.time && there.length > 12 ? timeTicks(there[0], there[there.length - 1], c.time) : null;
        const steps = c.xLog && there.length > 0 ? logTicks(Math.min(c.xMin > 0 ? c.xMin : there[0], there[0]), there[there.length - 1])
            : !c.time && (there.length > 12 || hasXMin && there.length > 0) ? ticksOver(Math.min(hasXMin ? c.xMin : there[0], there[0]), there[there.length - 1]) : null;
        const xLow = steps ? steps[0] : (there[0] || 0), xHigh = steps ? steps[steps.length - 1] : (there.length ? there[there.length - 1] : 0);
        const xCompact = Math.max(Math.abs(xLow), Math.abs(xHigh)) >= 10000;
        const xTick = v => xCompact ? v.toLocaleString(undefined, { notation: 'compact', maximumFractionDigits: 1 }) : v.toLocaleString(undefined, { maximumFractionDigits: 4 });
        let right = 16;
        const plotH = height - topGap - bottom;
        // (On an axis in powers of ten, the place is of the number's logarithm. As ChartPicture's Sy and Sx.)
        const sy = v => c.yLog ? Math.log10(Math.max(v, 1e-300)) : v, sx = v => c.xLog ? Math.log10(Math.max(v, 1e-300)) : v;
        const y = v => topGap + plotH - (sy(v) - sy(low)) / (sy(high) - sy(low)) * plotH;
        // Wider than the frame (Ctrl and the wheel): the rows spread across, slid as the reader slid them (DESIGN.md §11.67).
        const wider = scaled() && scaled().name === c.name ? scaled() : null;
        // (The names at the ends of the lines stand past the plot: wider than the frame, the ends are not in sight.)
        // (Along time, the last row is to be the last in time: its end is then at the right.)
        let labelEnds = !wider && ends.length > 0 && ends.every(e => e === n - 1) && (!places || places[n - 1] === there[there.length - 1]);
        if (labelEnds) {
            const at = series.map(s => y(s.values[n - 1])).sort((a, b) => a - b);
            labelEnds = at.every((v, i) => i === 0 || v - at[i - 1] >= 14);       // names that would sit on one another are left to the legend
        }
        if (labelEnds) right = Math.max(...series.map(s => wide(s.name))) + 18;
        const plotW = width - left - right, inner = plotW * (wider ? wider.k : 1);
        const off = wider ? Math.min(Math.max(wider.off, 0), inner - plotW) : 0, band = inner / n;
        // Bars stand in the middle of their share of the width; the points of a line go from edge to edge.
        const along = v => left - off + 12 + (xHigh === xLow ? (inner - 24) / 2 : (inner - 24) * (sx(v) - sx(xLow)) / (sx(xHigh) - sx(xLow)));
        // A straight line of the numbers (a fit's) from one place to another: on an axis in powers of ten it is not
        // straight, so it is drawn in short steps; where it goes to 0 or under on a side in powers of ten, it stops.
        const straight = (x1, y1, x2, y2) => {
            if (!c.xLog && !c.yLog) return `M${along(x1).toFixed(1)},${y(y1).toFixed(1)}L${along(x2).toFixed(1)},${y(y2).toFixed(1)}`;
            let d = '', down = false;
            for (let k = 0; k <= 48; k++) {
                const px = c.xLog ? Math.pow(10, sx(x1) + (sx(x2) - sx(x1)) * k / 48) : x1 + (x2 - x1) * k / 48;
                const py = x2 === x1 ? y1 : y1 + (y2 - y1) * (px - x1) / (x2 - x1);
                if (c.yLog && py <= 0) { down = false; continue; }
                d += `${down ? 'L' : 'M'}${along(px).toFixed(1)},${y(py).toFixed(1)}`;
                down = true;
            }
            return d;
        };
        const x = places ? i => along(places[i] === null || places[i] === undefined ? xLow : places[i])
            : lined ? i => left - off + 12 + (n === 1 ? (inner - 24) / 2 : (inner - 24) * i / (n - 1)) : i => left - off + band * (i + 0.5);

        const root = svg('svg', { width, height, role: 'img', 'aria-label': `${c.title || c.name}: ${c.kind}, ${series.map(s => s.name).join(', ')}` });
        chartAxis = { name: c.name, root, left, plotW, n };
        if (yLabel) root.append(svg('text', { x: 8, y: 12, class: 'tick axis' }, yLabel));
        if (xLabel) root.append(svg('text', { x: left + plotW / 2, y: height - 6, class: 'tick axis', 'text-anchor': 'middle' }, xLabel));
        // The grid and the axis: hairlines, a step off the surface.
        for (const v of ticks) {
            if (v === 0 || shape.grid) root.append(svg('line', { x1: left, x2: left + plotW, y1: y(v), y2: y(v), class: v === 0 ? 'base' : 'grid' }));
            root.append(svg('text', { x: left - 8, y: y(v) + 4, class: 'tick', 'text-anchor': 'end' }, tick(v)));
        }
        // The names along the bottom: every one when they fit side by side, else every second, third…
        const widest = Math.max(...c.categories.map(wide));
        chartAxis.need = Math.max(widest + 10, 24);
        const every = Math.max(Math.ceil((widest + 10) / (lined && n > 1 ? (inner - 24) / (n - 1) : band)), 1);
        const namesAt = height - bottom + 18;
        if (Array.isArray(c.edgeNames) && c.edgeNames.length === n + 1) {
            // (Of a histogram: where each bin begins and ends, at the edges between the bars. DESIGN.md §11.242.)
            let end = -Infinity;
            c.edgeNames.forEach((name, i) => {
                const at = left - off + band * i, half = wide(name) / 2;
                if (at - half < end + 8) return;
                root.append(svg('text', { x: at, y: namesAt, class: 'tick', 'text-anchor': 'middle' }, name));
                end = at + half;
            });
        } else if (steps) {
            for (const v of steps) root.append(svg('text', { x: along(v), y: namesAt, class: 'tick', 'text-anchor': 'middle' }, xTick(v)));
        } else if (times) {
            // (Steps of time, from the left: one that would stand on the one before is left out.)
            let end = -Infinity;
            for (const [at, name] of times) {
                const half = wide(name) / 2;
                if (along(at) - half < end + 8) continue;
                root.append(svg('text', { x: along(at), y: namesAt, class: 'tick', 'text-anchor': 'middle' }, name));
                end = along(at) + half;
            }
        } else if (places) {
            // Each number where it is, from the left: one that would stand on the one before is left out.
            let end = -Infinity;
            const seen = new Set();
            c.categories.map((_, i) => i).filter(i => places[i] !== null && places[i] !== undefined && !seen.has(places[i]) && seen.add(places[i]))
                .sort((a, b) => places[a] - places[b]).forEach(i => {
                    const half = wide(c.categories[i]) / 2;
                    if (x(i) - half < end + 8) return;
                    root.append(svg('text', { x: x(i), y: namesAt, class: 'tick', 'text-anchor': 'middle' }, c.categories[i]));
                    end = x(i) + half;
                });
        } else c.categories.forEach((name, i) => {
            if (i % every === 0) root.append(svg('text', { x: x(i), y: namesAt, class: 'tick', 'text-anchor': 'middle' }, name));
        });

        const hover = svg('rect', { class: 'hover', x: 0, y: topGap, width: 0, height: plotH, visibility: 'hidden' });
        root.append(hover);
        // The bars of how far each value may be off, with a short stroke across each end (as ChartPicture's Offs).
        const offsOf = (k, xAt, cls, cap = 4, style = 'stroke-width: 1.4') => {
            series[k].values.forEach((v, i) => {
                const e = offBy(k, i);
                if (none(v) || !e) return;
                const top = y(v + e), foot = y(c.yLog && v - e <= 0 ? low : v - e), at = xAt(i);
                root.append(svg('path', { d: `M${at.toFixed(1)},${top.toFixed(1)}L${at.toFixed(1)},${foot.toFixed(1)}M${(at - cap).toFixed(1)},${top.toFixed(1)}L${(at + cap).toFixed(1)},${top.toFixed(1)}M${(at - cap).toFixed(1)},${foot.toFixed(1)}L${(at + cap).toFixed(1)},${foot.toFixed(1)}`, class: cls, style }));
            });
        };
        if (lined) {
            // (Of a scatter the lines first: the points stand on them.)
            series.map((s, k) => k).sort((a, b) => (scatter && !asLine(series[a].name) ? 1 : 0) - (scatter && !asLine(series[b].name) ? 1 : 0)).forEach(k => {
                const s = series[k];
                // Of a scatter: its points alone, or (a column it draws as a line) a straight line from the least along
                // the bottom to the most, without points.
                if (scatter) {
                    let drawn = s.values.map((_, i) => i).filter(i => !none(s.values[i]));
                    if ((c.lined || []).includes(s.name)) {
                        if (places) drawn = drawn.sort((a, b) => places[a] - places[b]);
                        // (A fit's line on an axis in powers of ten: from its first point to its last, in short steps.)
                        const fitted = places && (c.straight || []).includes(s.name);
                        const d = fitted && (c.xLog || c.yLog) && drawn.length > 1
                            ? straight(places[drawn[0]], s.values[drawn[0]], places[drawn[drawn.length - 1]], s.values[drawn[drawn.length - 1]])
                            : drawn.map((i, at) => `${at === 0 ? 'M' : 'L'}${x(i).toFixed(1)},${y(s.values[i]).toFixed(1)}`).join('');
                        if (d) root.append(svg('path', { d, class: 'line s' + (k + 1), style: `stroke-width: ${shape.line}` }));
                        // The line of a fit, past its points to the ends of the bottom, dashed (DESIGN.md §11.206; as the
                        // picture draws it: ChartPicture.Beyond).
                        if (fitted)
                            for (const [x1, y1, x2, y2] of beyond(drawn.map(i => [places[i], s.values[i]]), xLow, xHigh, c.yLog ? -Number.MAX_VALUE : low, high))
                                root.append(svg('path', { d: straight(x1, y1, x2, y2), class: 'line s' + (k + 1), style: `stroke-width: ${shape.line}; stroke-dasharray: 6 4; stroke-linecap: butt` }));
                    } else {
                        offsOf(k, x, 'line s' + (k + 1));
                        for (const i of drawn) {
                            root.append(shape.dots === 'square'
                                ? svg('rect', { x: x(i) - 3.6, y: y(s.values[i]) - 3.6, width: 7.2, height: 7.2, class: 'dot s' + (k + 1) })
                                : svg('circle', { cx: x(i), cy: y(s.values[i]), r: 4, class: 'dot s' + (k + 1) }));
                        }
                    }
                    return;
                }
                // A line through the numbers that are there; where one is missing, the line stops and starts again.
                // (Straight from point to point, or, in a style of round shapes, a curve that leaves and arrives level.)
                const to = (i, from) => {
                    const px = x(i).toFixed(1), py = y(s.values[i]).toFixed(1);
                    if (from < 0) return `M${px},${py}`;
                    if (!shape.curve) return `L${px},${py}`;
                    const mid = ((x(from) + x(i)) / 2).toFixed(1);
                    return `C${mid},${y(s.values[from]).toFixed(1)} ${mid},${py} ${px},${py}`;
                };
                let d = '', pen = -1;
                s.values.forEach((v, i) => {
                    if (v === null || v === undefined) { pen = -1; return; }
                    d += to(i, pen);
                    pen = i;
                });
                // An area: what is under the line, filled lightly (the line still tells; the fill says "how much").
                if (c.kind === 'area') {
                    let run = [];
                    const fill = () => {
                        if (run.length > 0) root.append(svg('path', { class: 'area', style: `fill: var(--s${k + 1}); opacity: ${shape.area}`,
                            d: `M${x(run[0]).toFixed(1)},${y(0).toFixed(1)}L${x(run[0]).toFixed(1)},${y(s.values[run[0]]).toFixed(1)}` + run.slice(1).map((i, at) => to(i, run[at])).join('') + `L${x(run[run.length - 1]).toFixed(1)},${y(0).toFixed(1)}Z` }));
                        run = [];
                    };
                    s.values.forEach((v, i) => { if (v === null || v === undefined) fill(); else run.push(i); });
                    fill();
                }
                root.append(svg('path', { d, class: 'line s' + (k + 1), style: `stroke-width: ${shape.line}` }));
                offsOf(k, x, 'line s' + (k + 1));
                // The points: round, square, the last alone, or none (as the style has them).
                const lastThere = s.values.reduce((last, v, i) => v === null || v === undefined ? last : i, -1);
                if (n <= 40 && shape.dots !== 'none') s.values.forEach((v, i) => {
                    if (v === null || v === undefined || (shape.dots === 'last' && i !== lastThere)) return;
                    root.append(shape.dots === 'square'
                        ? svg('rect', { x: x(i) - 3.6, y: y(v) - 3.6, width: 7.2, height: 7.2, class: 'dot s' + (k + 1) })
                        : svg('circle', { cx: x(i), cy: y(v), r: shape.dots === 'last' ? 3.2 : 4, class: 'dot s' + (k + 1) }));
                });
                if (labelEnds) root.append(svg('text', { x: x(n - 1) + 10, y: y(s.values[n - 1]) + 4, class: 'label' }, s.name));
            });
        } else if (stacked) {
            // Bars stacked: the parts of each whole one on another (what is above zero upward, what is under it downward),
            // a gap of the surface between them; round where the whole ends.
            const each = Math.max(Math.min(shape.bar * 1.7, band * 0.6), 1);
            c.categories.forEach((_, i) => {
                let up = 0, down = 0;
                const parts = series.map((s, k) => ({ k, v: s.values[i] })).filter(p => p.v);
                const lastUp = parts.filter(p => p.v > 0).pop(), lastDown = parts.filter(p => p.v < 0).pop();
                for (const p of parts) {
                    const from = p.v > 0 ? up : down, to = from + p.v;
                    if (p.v > 0) up = to; else down = to;
                    const x0 = x(i) - each / 2, top = Math.min(y(from), y(to)), h = Math.max(Math.abs(y(to) - y(from)) - (from === 0 ? 0 : 2), 0.5);
                    const y0 = p.v > 0 ? top : top + (from === 0 ? 0 : 2), r = p === lastUp || p === lastDown ? Math.min(shape.round, each / 2, h) : 0;
                    const d = p.v > 0
                        ? `M${x0},${y0 + h}V${y0 + r}Q${x0},${y0} ${x0 + r},${y0}H${x0 + each - r}Q${x0 + each},${y0} ${x0 + each},${y0 + r}V${y0 + h}Z`
                        : `M${x0},${y0}V${y0 + h - r}Q${x0},${y0 + h} ${x0 + r},${y0 + h}H${x0 + each - r}Q${x0 + each},${y0 + h} ${x0 + each},${y0 + h - r}V${y0}Z`;
                    root.append(svg('path', { d, class: 'bar s' + (p.k + 1) }));
                }
                // Few of them: what each whole comes to, over it.
                if (n <= 12 && up > 0 && band >= wide(tick(up)) + 6) root.append(svg('text', { x: x(i), y: y(up) - 5, class: 'label', 'text-anchor': 'middle' }, tick(up)));
            });
        } else {
            // Bars: thin, with air between the groups; a gap of the surface between neighbors; round at the end that tells.
            // (Of a histogram the bars touch, a hairline of the ground between them, square: a bin runs on into the next.
            // As ChartPicture draws it.)
            const hist = c.kind === 'hist', gap = hist ? 0 : 2;
            const count = series.length, each = hist ? Math.max((band - 1) / count, 0.5) : Math.max(Math.min(shape.bar, (band * 0.8 - (count - 1) * 2) / count), 1), group = count * each + (count - 1) * gap;
            series.forEach((s, k) => s.values.forEach((v, i) => {
                if (v === null || v === undefined || v === 0) return;
                const x0 = x(i) - group / 2 + k * (each + gap), y0 = y(Math.max(v, 0)), h = Math.abs(y(v) - y(0)), r = hist ? 0 : Math.min(shape.round, each / 2, h);
                // Square where it stands on the baseline, round where it ends.
                const d = v > 0
                    ? `M${x0},${y0 + h}V${y0 + r}Q${x0},${y0} ${x0 + r},${y0}H${x0 + each - r}Q${x0 + each},${y0} ${x0 + each},${y0 + r}V${y0 + h}Z`
                    : `M${x0},${y0}V${y0 + h - r}Q${x0},${y0 + h} ${x0 + r},${y0 + h}H${x0 + each - r}Q${x0 + each},${y0 + h} ${x0 + each},${y0 + h - r}V${y0}Z`;
                root.append(svg('path', { d, class: 'bar s' + (k + 1) }));
                // (How far it may be off: a bar through its end, in the color of the words, over the bar. As ChartPicture.)
                const e = offBy(k, i), mid = x0 + each / 2, cap = Math.min(each / 2 - 1, 5);
                if (e) root.append(svg('path', { d: `M${mid},${y(v + e)}L${mid},${y(v - e)}M${mid - cap},${y(v + e)}L${mid + cap},${y(v + e)}M${mid - cap},${y(v - e)}L${mid + cap},${y(v - e)}`, style: 'fill: none; stroke: currentColor; stroke-width: 1.4' }));
                // One set of bars, and few of them: the number on each. More than that is read off the axis and the table.
                if (count === 1 && n <= 12 && band >= wide(tick(v)) + 6)
                    root.append(svg('text', { x: x(i), y: v > 0 ? (e ? y(v + e) : y0) - 5 : (e ? y(v - e) : y0 + h) + 13, class: 'label', 'text-anchor': 'middle' }, tick(v)));
            }));
        }
        const cross = svg('line', { class: 'cross', y1: topGap, y2: topGap + plotH, visibility: 'hidden' });
        root.append(cross);

        // Over the plot: the place the mouse is over, and what every series is there.
        const over = svg('rect', { x: left, y: topGap, width: plotW, height: plotH, fill: 'transparent' });
        over.addEventListener('mousemove', e => {
            const at = drawingPoint(root, e).x;
            // (Over a column of numbers: the place nearest the pointer.)
            const i = places ? places.reduce((best, p, k) => none(p) || (best >= 0 && Math.abs(x(k) - at) >= Math.abs(x(best) - at)) ? best : k, -1)
                : Math.min(Math.max(lined && n > 1 ? Math.round((at - left + off - 12) / ((inner - 24) / (n - 1))) : Math.floor((at - left + off) / band), 0), n - 1);
            if (i < 0) return;
            if (lined) { cross.setAttribute('x1', x(i)); cross.setAttribute('x2', x(i)); cross.setAttribute('visibility', 'visible'); }
            else { hover.setAttribute('x', left - off + band * i); hover.setAttribute('width', band); hover.setAttribute('visibility', 'visible'); }
            chartTip.replaceChildren(el('div', 'at', c.categories[i]));
            series.forEach((s, k) => {
                const row = el('div', 'row');
                const v = s.values[i];
                row.append(el('i', 's' + (k + 1) + (asLine(s.name) ? ' line' : scatter ? ' point' : '')), el('span', 'name', s.name), el('span', 'value', v === null || v === undefined ? '—' : full(v) + (offBy(k, i) ? ' ± ' + offBy(k, i).toLocaleString(undefined, { maximumFractionDigits: 4 }) : '')));
                chartTip.append(row);
            });
            if (stacked && series.length > 1) {
                const row = el('div', 'row sum');
                row.append(el('i', ''), el('span', 'name', 'Σ'), el('span', 'value', full(series.reduce((sum, s) => sum + (s.values[i] || 0), 0))));
                chartTip.append(row);
            }
            chartTip.hidden = false;
            const page = document.documentElement;
            chartTip.style.left = Math.min(e.clientX + 14, page.clientWidth - chartTip.offsetWidth - 8) + 'px';
            chartTip.style.top = Math.min(e.clientY + 14, page.clientHeight - chartTip.offsetHeight - 8) + 'px';
        });
        over.addEventListener('mouseleave', () => { chartTip.hidden = true; cross.setAttribute('visibility', 'hidden'); hover.setAttribute('visibility', 'hidden'); });
        root.append(over);
        if (wider) clipAcross(root, left, plotW, height);
        chartIn.append(root);
    }

    // Wider than the frame, what is drawn of the rows is cut at the plot's left and right edges: the bars, the lines, the
    // names along the bottom, the numbers over the bars. The numbers up the side and the lines across stay whole.
    function clipAcross(root, x, w, h) {
        const NS = 'http://www.w3.org/2000/svg', id = 'plotclip';
        const clip = document.createElementNS(NS, 'clipPath'), rect = document.createElementNS(NS, 'rect');
        clip.setAttribute('id', id);
        for (const [k, v] of [['x', x], ['y', 0], ['width', w], ['height', h]]) rect.setAttribute(k, v);
        clip.append(rect);
        for (const one of [...root.children]) {
            const tag = one.tagName;
            const across = tag === 'path' || tag === 'circle' || tag === 'polyline'
                || tag === 'rect' && one.getAttribute('fill') !== 'transparent'
                || tag === 'line' && one.classList.contains('cross')
                || tag === 'text' && (one.classList.contains('label') || one.getAttribute('text-anchor') === 'middle');
            if (across) one.setAttribute('clip-path', `url(#${id})`);
        }
        root.prepend(clip);
    }

    // Bars lying: the names down the left (each whole on its own line, so that long names and many of them are read),
    // the numbers along the bottom. Each bar as thick as it needs; more of them than the frame is tall are scrolled to.
    function drawAcross(c, svg, series, ticks, low, high, tick, full, wide, width, height) {
        const chartIn = chartInto || chartBox;
        const n = c.categories.length, count = series.length;
        const shape = CHART_SHAPES[c.style] || CHART_SHAPES.standard, thick = shape.bar / 24;
        let each = (count === 1 ? 16 : Math.max(Math.min(12, 44 / count), 5)) * thick, gap = 2, group = count * each + (count - 1) * gap;
        const topGap = 10, bottom = 26;
        const base = Math.max(group + 10, Math.min((height - topGap - bottom) / n, group + 28));
        // Shorter (Ctrl and the wheel): the rows thinner, more of them in the frame, down to all; the bars thinner with
        // them when the row has no room for them as they were.
        const shorter = scaled() && scaled().name === c.name ? scaled() : null;
        const band = base * (shorter ? shorter.k : 1);
        if (band < group + 10) {
            const f = band / (group + 10);
            each *= f;
            gap *= f;
            group = count * each + (count - 1) * gap;
        }
        const total = Math.max(n * band + topGap + bottom, height);
        if (total > height) width -= 14;        // (the bar to scroll by)
        // The names: as wide as the widest, up to a third of the frame (a longer one is cut, and told whole to the pointer).
        const left = Math.min(Math.max(...c.categories.map(wide)) + 16, width * 0.34);
        const cut = name => {
            if (wide(name) <= left - 12) return name;
            let short = name;
            while (short.length > 1 && wide(short + '…') > left - 12) short = short.slice(0, -1);
            return short + '…';
        };
        const all = series.flatMap(s => s.values).filter(v => v !== null && v !== undefined);
        const right = count === 1 && n <= 60 ? Math.max(...all.map(v => wide(tick(v))), 0) + 14 : 16;
        const plotW = width - left - right, plotH = n * band;
        const x = v => left + (v - low) / (high - low) * plotW, y = i => topGap + band * i;
        const root = svg('svg', { width, height: total, role: 'img', 'aria-label': `${c.name}: ${c.kind}, ${series.map(s => s.name).join(', ')}` });
        for (const v of ticks) {
            if (v === 0 || shape.grid) root.append(svg('line', { x1: x(v), x2: x(v), y1: topGap, y2: topGap + plotH, class: v === 0 ? 'base' : 'grid' }));
            root.append(svg('text', { x: x(v), y: topGap + plotH + 16, class: 'tick', 'text-anchor': 'middle' }, tick(v)));
        }
        const hover = svg('rect', { class: 'hover', x: 0, y: 0, width, height: band, visibility: 'hidden' });
        root.append(hover);
        c.categories.forEach((name, i) => {
            const label = svg('text', { x: left - 8, y: y(i) + band / 2 + 4, class: 'tick', 'text-anchor': 'end' }, cut(name));
            root.append(label);
            series.forEach((s, k) => {
                const v = s.values[i];
                if (v === null || v === undefined || v === 0) return;
                const y0 = y(i) + (band - group) / 2 + k * (each + gap), x0 = Math.min(x(0), x(v)), w = Math.abs(x(v) - x(0)), r = Math.min(shape.round, each / 2, w);
                // Square where it stands on the baseline, round where it ends.
                const d = v > 0
                    ? `M${x0},${y0}H${x0 + w - r}Q${x0 + w},${y0} ${x0 + w},${y0 + r}V${y0 + each - r}Q${x0 + w},${y0 + each} ${x0 + w - r},${y0 + each}H${x0}Z`
                    : `M${x0 + w},${y0}H${x0 + r}Q${x0},${y0} ${x0},${y0 + r}V${y0 + each - r}Q${x0},${y0 + each} ${x0 + r},${y0 + each}H${x0 + w}Z`;
                root.append(svg('path', { d, class: 'bar s' + (k + 1) }));
                // One set of bars: the number at the end of each.
                if (count === 1 && n <= 60) root.append(svg('text', { x: v > 0 ? x0 + w + 6 : x0 - 6, y: y0 + each / 2 + 4, class: 'label', 'text-anchor': v > 0 ? 'start' : 'end' }, tick(v)));
            });
        });
        // Over the plot: the line the mouse is over, and what every series is there.
        const over = svg('rect', { x: 0, y: topGap, width, height: plotH, fill: 'transparent' });
        over.addEventListener('mousemove', e => {
            const i = Math.min(Math.max(Math.floor((drawingPoint(root, e).y - topGap) / band), 0), n - 1);
            hover.setAttribute('y', y(i));
            hover.setAttribute('visibility', 'visible');
            chartTip.replaceChildren(el('div', 'at', c.categories[i]));
            series.forEach((s, k) => {
                const row = el('div', 'row'), v = s.values[i];
                row.append(el('i', 's' + (k + 1)), el('span', 'name', s.name), el('span', 'value', v === null || v === undefined ? '—' : full(v)));
                chartTip.append(row);
            });
            chartTip.hidden = false;
            const page = document.documentElement;
            chartTip.style.left = Math.min(e.clientX + 14, page.clientWidth - chartTip.offsetWidth - 8) + 'px';
            chartTip.style.top = Math.min(e.clientY + 14, page.clientHeight - chartTip.offsetHeight - 8) + 'px';
        });
        over.addEventListener('mouseleave', () => { chartTip.hidden = true; hover.setAttribute('visibility', 'hidden'); });
        root.append(over);
        chartAxis = { name: c.name, root, down: true, topGap, n, base, band, room: height - topGap - bottom };
        const box = el('div', 'across');
        box.append(root);
        chartIn.append(box);
    }

    // The chart as a picture that stands by itself, to paste into a slide or a document: its name, what its colors
    // name, and what is drawn, on its ground, every color and size written into it (the page's style sheet does not go
    // with it). As SVG (its text), or as PNG (base64), twice as fine as it is on the screen.
    async function chartPicture(as) {
        if (!chart || chartBox.hidden) return undefined;
        const was = chartBox.classList.contains('numbers');
        if (was) { chartBox.classList.remove('numbers'); drawChart(); }
        try {
            const c = chart, NS = 'http://www.w3.org/2000/svg';
            const drawn = chartBox.querySelector(':scope > svg, .across > svg, .pie > svg');
            if (!drawn) return undefined;
            const node = (tag, attrs, text) => {
                const made = document.createElementNS(NS, tag);
                for (const key in attrs) made.setAttribute(key, attrs[key]);
                if (text !== undefined) made.textContent = text;
                return made;
            };
            const look = getComputedStyle(chartBox), font = look.fontFamily, size = parseFloat(look.fontSize) || 13;
            const ink = look.color, soft = getComputedStyle(chartBox.querySelector('.about') || chartBox).color;
            // (Soro's own colors are drawn on the editor's ground: the picture takes that ground with it.)
            const ground = chartBox.classList.contains('own-ground') ? look.backgroundColor : getComputedStyle(document.body).backgroundColor;
            const measure = document.createElement('canvas').getContext('2d');
            const wide = (said, weight = 400, px = size) => { measure.font = `${weight} ${px}px ${font}`; return measure.measureText(said).width; };

            // What is drawn, with what the style sheet gave each mark written on the mark itself.
            const body = drawn.cloneNode(true), from = [drawn, ...drawn.querySelectorAll('*')], to = [body, ...body.querySelectorAll('*')];
            body.removeAttribute('viewBox');      // (the whole chart, however near it is looked at here)
            from.forEach((one, i) => {
                const copy = to[i];
                if (one === drawn) return;
                const style = getComputedStyle(one);
                if (one.getAttribute('visibility') === 'hidden' || one.getAttribute('fill') === 'transparent') { copy.remove(); return; }
                copy.removeAttribute('class');
                copy.removeAttribute('style');
                for (const [name, value] of [['fill', style.fill], ['stroke', style.stroke], ['stroke-width', style.strokeWidth], ['opacity', style.opacity], ['stroke-linejoin', style.strokeLinejoin], ['stroke-linecap', style.strokeLinecap]])
                    if (value && !(name === 'opacity' && value === '1') && !(name.startsWith('stroke-') && style.stroke === 'none')) copy.setAttribute(name, value);
                if (one.tagName === 'text') { copy.setAttribute('font-family', font); copy.setAttribute('font-size', style.fontSize); if (style.fontWeight !== '400') copy.setAttribute('font-weight', style.fontWeight); }
            });
            const bodyW = drawn.width.baseVal.value, bodyH = drawn.height.baseVal.value;

            // Over it: the name, what the numbers are of, and (two series or more) what each color names.
            const pad = 16, about = [c.yLabel ? null : c.unit, c.note].filter(Boolean).join(' · ');
            const keys = c.kind === 'pie' ? [] : [...chartBox.querySelectorAll('.legend .key')].map(key => ({ name: key.textContent, color: getComputedStyle(key.querySelector('i')).backgroundColor, line: key.querySelector('i').classList.contains('line') }));
            const head = keys.length > 0 ? 62 : 40;
            // Beside a pie: every part with its number and its share (they are a list on the page, and letters here).
            const rows = c.kind === 'pie' ? [...chartBox.querySelectorAll('.pie .list > i')].map(mark => {
                const cells = [mark.nextElementSibling, mark.nextElementSibling.nextElementSibling, mark.nextElementSibling.nextElementSibling.nextElementSibling];
                return { color: mark.classList.contains('none') ? null : getComputedStyle(mark).backgroundColor, cells: cells.map(cell => cell.textContent), sum: cells[0].classList.contains('sum') };
            }) : [];
            const columns = [0, 1, 2].map(i => Math.max(0, ...rows.map(row => wide(row.cells[i], row.sum ? 600 : 400))));
            const listW = rows.length > 0 ? 18 + columns[0] + 18 + columns[1] + 14 + columns[2] : 0;
            const width = Math.max(c.kind === 'pie' ? pad + bodyW + 32 + listW + pad : chartBox.clientWidth, pad * 2 + wide(c.name, 600, size * 1.15) + 12 + wide(about));
            const height = head + Math.max(bodyH, rows.length * 22) + pad;
            const root = node('svg', { xmlns: NS, width, height, viewBox: `0 0 ${width} ${height}`, 'font-family': font, 'font-size': size });
            root.append(node('rect', { width, height, fill: ground }));
            root.append(node('text', { x: pad, y: 26, fill: ink, 'font-weight': 600, 'font-size': size * 1.15 }, c.name));
            if (about) root.append(node('text', { x: pad + wide(c.name, 600, size * 1.15) + 12, y: 26, fill: soft }, about));
            let at = pad;
            for (const key of keys) {
                root.append(key.line ? node('rect', { x: at, y: 45, width: 14, height: 2, rx: 1, fill: key.color }) : node('rect', { x: at, y: 41, width: 10, height: 10, rx: 2, fill: key.color }));
                root.append(node('text', { x: at + (key.line ? 20 : 16), y: 50, fill: soft }, key.name));
                at += (key.line ? 20 : 16) + wide(key.name) + 18;
            }
            body.setAttribute('x', c.kind === 'pie' ? pad : 0);
            body.setAttribute('y', head);
            root.append(body);
            rows.forEach((row, i) => {
                const x0 = pad + bodyW + 32, y0 = head + Math.max((bodyH - rows.length * 22) / 2, 0) + i * 22 + 15, weight = row.sum ? 600 : 400;
                if (row.sum) root.append(node('rect', { x: x0 + 18, y: y0 - 17, width: listW - 18, height: 1, fill: soft, opacity: 0.4 }));
                if (row.color) root.append(node('rect', { x: x0, y: y0 - 9, width: 10, height: 10, rx: 2, fill: row.color }));
                root.append(node('text', { x: x0 + 18, y: y0, fill: ink, 'font-weight': weight }, row.cells[0]));
                root.append(node('text', { x: x0 + 18 + columns[0] + 18 + columns[1], y: y0, fill: ink, 'font-weight': weight, 'text-anchor': 'end' }, row.cells[1]));
                root.append(node('text', { x: x0 + listW, y: y0, fill: soft, 'text-anchor': 'end' }, row.cells[2]));
            });
            const svgText = '<?xml version="1.0" encoding="UTF-8"?>\n' + new XMLSerializer().serializeToString(root);
            if (as !== 'png') return svgText;
            // The same picture on a canvas, two dots for each one of the screen.
            const image = new Image();
            await new Promise((done, failed) => { image.onload = done; image.onerror = failed; image.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svgText); });
            const canvas = document.createElement('canvas');
            canvas.width = Math.round(width * 2);
            canvas.height = Math.round(height * 2);
            canvas.getContext('2d').drawImage(image, 0, 0, canvas.width, canvas.height);
            return canvas.toDataURL('image/png').split(',')[1];
        } finally {
            if (was) { chartBox.classList.add('numbers'); drawChart(); }
        }
    }

    // A pie: the parts of one whole, a slice for each row, from the top and round as the rows come. Beside it, every
    // part with its number and its share (the slices alone tell no numbers). More parts than there are hues: the
    // smallest are one slice, "other", in gray. What is nothing or less is no part of a whole, and is left out.
    function drawPie(c, svg, width, height) {
        const chartIn = chartInto || chartBox;
        const values = c.series[0] ? c.series[0].values : [];
        let parts = c.categories.map((name, i) => ({ name, value: values[i] })).filter(p => typeof p.value === 'number' && p.value > 0);
        const left = c.categories.length - parts.length;
        const most = mostSeries(c), hole = (CHART_SHAPES[c.style] || CHART_SHAPES.standard).hole;
        if (parts.length > most) {
            const kept = new Set([...parts].sort((a, b) => b.value - a.value).slice(0, most - 1));
            const rest = parts.filter(p => !kept.has(p));
            parts = parts.filter(p => kept.has(p)).concat({ name: say('pieOther', rest.length), value: rest.reduce((sum, p) => sum + p.value, 0), other: true });
        }
        const total = parts.reduce((sum, p) => sum + p.value, 0);
        const full = v => v.toLocaleString(undefined, { maximumFractionDigits: 4 }) + (c.unit ? ' ' + c.unit : '');
        const share = v => (v / total * 100).toLocaleString(undefined, { maximumFractionDigits: 1 }) + '%';
        const box = el('div', 'pie');
        const size = Math.max(Math.min(height - 24, width * 0.5, 420), 60), r = size / 2 - 2;
        const root = svg('svg', { width: size, height: size, role: 'img', 'aria-label': `${c.name}: pie, ${parts.map(p => `${p.name} ${share(p.value)}`).join(', ')}` });
        const list = el('div', 'list');
        let turned = 0;
        parts.forEach((p, k) => {
            const from = turned / total * 2 * Math.PI, to = (turned + p.value) / total * 2 * Math.PI;
            turned += p.value;
            const at = (angle, reach = r) => `${(size / 2 + reach * Math.sin(angle)).toFixed(2)},${(size / 2 - reach * Math.cos(angle)).toFixed(2)}`;
            const big = to - from > Math.PI ? 1 : 0, inner = r * hole;
            const kind = p.other ? 'other' : 's' + (k + 1);
            // (A style with a hole: a ring, what the whole comes to written in the middle of it.)
            const slice = parts.length === 1
                ? svg('circle', hole ? { cx: size / 2, cy: size / 2, r: (r + inner) / 2, class: 'slice ring ' + kind, style: `stroke-width: ${r - inner}` } : { cx: size / 2, cy: size / 2, r, class: 'slice bar ' + kind })
                : svg('path', { d: hole
                    ? `M${at(from)}A${r},${r} 0 ${big} 1 ${at(to)}L${at(to, inner)}A${inner},${inner} 0 ${big} 0 ${at(from, inner)}Z`
                    : `M${size / 2},${size / 2}L${at(from)}A${r},${r} 0 ${big} 1 ${at(to)}Z`, class: 'slice bar ' + kind });
            const row = [el('i', kind), el('span', 'name', p.name), el('span', 'amount', full(p.value)), el('span', 'share', share(p.value))];
            const tell = on => { slice.classList.toggle('told', on); for (const cell of row) cell.classList.toggle('told', on); };
            slice.addEventListener('mousemove', e => {
                tell(true);
                chartTip.replaceChildren(el('div', 'at', p.name));
                const line = el('div', 'row');
                line.append(el('i', kind), el('span', 'name', share(p.value)), el('span', 'value', full(p.value)));
                chartTip.append(line);
                chartTip.hidden = false;
                const page = document.documentElement;
                chartTip.style.left = Math.min(e.clientX + 14, page.clientWidth - chartTip.offsetWidth - 8) + 'px';
                chartTip.style.top = Math.min(e.clientY + 14, page.clientHeight - chartTip.offsetHeight - 8) + 'px';
            });
            slice.addEventListener('mouseleave', () => { tell(false); chartTip.hidden = true; });
            for (const cell of row) { cell.addEventListener('mouseenter', () => tell(true)); cell.addEventListener('mouseleave', () => tell(false)); }
            root.append(slice);
            list.append(...row);
        });
        if (hole) root.append(svg('text', { x: size / 2, y: size / 2 + 6, class: 'label whole', 'text-anchor': 'middle' }, total.toLocaleString(undefined, { maximumFractionDigits: 4 })));
        list.append(el('i', 'none'), el('span', 'name sum', 'Σ'), el('span', 'amount sum', full(total)), el('span', 'share', '100%'));
        const side = el('div', 'side');
        side.append(list);
        if (left > 0) side.append(el('div', 'left-out', say('pieLeftOut', left)));
        box.append(root, side);
        chartIn.append(box);
    }

    // ---- layout ----

    // A row's place on the page. Past the height a browser can lay out, the rows are spread over
    // what it can: the scroll bar then moves through the table in proportion.
    function total() { return rows * ROW; }
    // The names, the filter boxes and the totals stay in place over the rows: what is left is where rows are seen.
    function rowsHeight() { return view.clientHeight - head.offsetHeight - filterBar.offsetHeight - (foot.hidden ? 0 : ROW); }
    function wholeRows() { return Math.max(Math.floor(rowsHeight() / ROW), 1); }
    // The first row seen when the last is seen at the bottom, and the scroll that shows it: the end of the scroll.
    // (What is scrolled is as high as the rows and the names over them. Reckoned without the names, a table of sixteen
    // million rows could be scrolled 48 rows past its last, and nothing was seen. DESIGN.md §11.383.)
    function lastTop() { return Math.max(rows - wholeRows(), 0); }
    function scrollEnd() { return MAX_HEIGHT - rowsHeight(); }
    function scale() { return total() > MAX_HEIGHT ? (lastTop() + 0.9) * ROW / scrollEnd() : 1; }
    // The row the grid was brought to when the rows are spread, and the scroll that stands for it: a pixel is more than a
    // row there, so the scroll alone does not tell which. It holds until the grid is scrolled otherwise.
    let placed = null;
    // The row at the top (with a fraction, partway through it; spread over a shorter page, a row always starts at the top).
    function topPlace() {
        if (scale() === 1) return view.scrollTop / ROW;
        if (placed && Math.abs(view.scrollTop - placed.at) < 0.5) return Math.min(placed.row, lastTop());
        return Math.max(0, Math.min(Math.floor(view.scrollTop * scale() / ROW), lastTop()));
    }
    function firstVisible() { return Math.floor(topPlace()); }
    function goTop(row) {
        if (scale() === 1) { view.scrollTop = row * ROW; return; }
        row = Math.floor(row);
        // (Not at the very start or end of the scroll unless the row is: the wheel could not go on from there.)
        view.scrollTop = Math.min(Math.max((row + 0.5) * ROW / scale(), row > 0 ? 1 : 0), scrollEnd() - (row < lastTop() ? 1 : 0));
        placed = { at: view.scrollTop, row };
        // (The scroll may be where it was, a row further: then nothing else says to draw.)
        schedule();
    }
    // The place at the top of what is drawn, while other rows stand in for those scrolled to (see toShow); else null.
    let standIn = null;
    // Where a row is drawn in the pane, which stays in the window: from the top of the rows' part of it.
    function topOf(row) { return (row - (standIn ?? topPlace())) * ROW; }

    function resize() {
        // Wide enough for the last line's number: with a filter, or only the marked rows, the rows shown still carry the
        // numbers of the whole table.
        // (With the names of bookmarks by the numbers: the numbers as wide as their digits, the names the room beside them.
        // The least width of the numbers alone stood as a blank at the left of a name.)
        const digits = String(Math.max(rows, fileRows) + 1).length * 8;
        gutter = nameRoom > 0 ? digits + 14 + nameRoom : Math.max(digits + 20, 44);
        // The corner, the filter's first box and the totals' label stand over the row numbers: as wide as they are.
        for (const first of [head.firstChild, filterBar.firstChild, foot.firstChild]) if (first) first.style.width = gutter + 'px';
        const width = gutter + widths.slice(0, columns).reduce((a, b) => a + b, 0);
        room.style.height = Math.min(total(), MAX_HEIGHT) + 'px';
        head.style.width = foot.style.width = filterBar.style.width = width + 'px';
        // The rows shown under a pivot's row have the source's columns: they may reach further than the pivot's own.
        room.style.width = Math.max(width, ...[...opened.values()].map(d => gutter + INSET + d.widths.reduce((a, b) => a + b, 0))) + 'px';
        // (The row under the last, to type a new one into, is no row of the table yet.)
        const held = rows - (isNewRow(tableRows) ? 1 : 0);
        sizeText.textContent = columns === 0 ? '' : filterable && !vis && held !== fileRows
            ? say('shown', held.toLocaleString(), fileRows.toLocaleString(), columns.toLocaleString())
            : say('size', (vis ? tableRows : held).toLocaleString(), columns.toLocaleString());
    }

    function layout() {
        resize();
        head.replaceChildren();
        const corner = el('div', 'corner');
        corner.style.width = gutter + 'px';
        corner.addEventListener('mousedown', () => select(0, 0, rows - 1, columns - 1));
        head.append(corner);
        for (let c = 0; c < columns; c++) {
            const cell = el('div', 'cell k-' + (kinds[c] || 'data') + (numbers[c] ? ' num' : ''));
            cell.append(el('span', 'name', header[c] || say('column', c + 1)));
            if (!header[c]) cell.classList.add('unnamed');
            // The type is shown when it says something the cells do not: a unit, a table, a date. Not "text".
            if (types[c] && types[c] !== 'text' && types[c] !== 'number') cell.append(el('span', 'type', types[c]));
            cell.style.width = widths[c] + 'px';
            cell.dataset.c = c;
            // (The line of the book that says it: the editor's cursor on that line marks the name. See paintLine.)
            if (lines[c]) cell.dataset.bookLines = lines[c];
            cell.classList.toggle('at-line', lineSays(c));
            cell.title = formulas[c] || header[c] || '';
            cell.addEventListener('mousedown', e => {
                // A click on a column's name selects the column; with Shift, from the active column to it.
                const from = e.shiftKey && selection ? selection.c0 : c;
                // The frame grows from what was marked to the column (the part of each in sight). DESIGN.md §11.73.
                const was = e.button === 0 && selection ? sightBox(bounds(selection)) : null;
                select(0, from, rows - 1, c);
                if (was) glide(was, sightBox(bounds(selection)), true);
                view.focus();
                e.preventDefault();
                if (e.button === 0 && e.detail === 1) point(c);
            });
            // In a book the column's name leads to the line that types it or calculates it.
            if (lines[c]) cell.addEventListener('dblclick', () => reveal(lines[c]));
            // The line between two names is caught from either side: a cell cuts off what reaches out of it,
            // so each cell holds the half of the line that lies in it.
            if (filterable) {
                // As in a spreadsheet: the mark at the right of a name opens the column's filter.
                const drop = el('div', 'drop', '▼');
                drop.addEventListener('mousedown', e => { e.preventDefault(); e.stopPropagation(); if (menuFor === gridMenu && menuColumn === c) closeMenu(); else openMenu(c, cell, gridMenu); });
                drop.addEventListener('dblclick', e => e.stopPropagation());
                cell.classList.add('has-drop');
                cell.append(drop);
            }
            cell.append(grip(c));
            if (c > 0) { const left = grip(c - 1); left.classList.add('left'); cell.append(left); }
            head.append(cell);
        }

        // After the last column of a table whose cells are typed: the place for a new column. What is typed there
        // is its name; in a book, or NAME = FORMULA.
        const shown = shownTable();
        if (editable && columns > 0 || shown && shown.typed && !shown.filter && ofOneFile(shown)) {
            const add = el('div', 'cell add', '+');
            add.title = say('addColumn');
            add.addEventListener('mousedown', e => {
                e.preventDefault();
                e.stopPropagation();
                if (editable) askText(say('addColumn'), say('columnName'), '', text => { if (text.trim()) shape('insertColumn', { column: columns, name: text }); });
                else askText(say('addColumn'), say('addColumnAbout'), '', text => { if (text.trim()) send('addColumn', { text }); });
            });
            head.append(add);
        }

        buildFilters();
        tools.hidden = !filterable;
        findLink.hidden = !editable;
        findLink.textContent = say('find');
        filterLink.textContent = say('filter');
        const marking = shownTable();
        marksBox.hidden = !(marking && marking.marks);
        // (Which of how many is of the table it was said for: another table in front, it is said again when gone to.)
        if (markCountOf !== table) { markCount.textContent = ''; markCountOf = table; }
        askMarkRuler(marking && marking.marks && !levels ? table : null);
        marksLink.textContent = '★ ' + say('marks');
        marksLink.title = say('marksWhy');
        lastMarkButton.title = say('lastMark');
        nextMarkButton.title = say('nextMark');
        aroundBox.title = say('aroundWhy');
        marksLink.classList.toggle('on', marksOn());
        if (marksOn() && document.activeElement !== aroundBox) aroundBox.value = String(marking.filter.around);

        foot.hidden = !totals;
        foot.replaceChildren();
        if (totals) {
            const label = el('div', 'num-cell', 'Σ');
            label.style.width = gutter + 'px';
            foot.append(label);
            totals.forEach((text, c) => {
                const cell = el('div', 'cell' + (numbers[c] ? ' num' : ''), text ?? (c === 0 ? say('total') : ''));
                cell.style.width = widths[c] + 'px';
                // In a book: the text goes to the `total` line that names the column (as a click on a cell goes to its `col` line).
                if (table !== null && totalLines[c]) {
                    cell.addEventListener('mousedown', e => {
                        if (e.button !== 0) return;
                        clearTimeout(pointing);
                        vscode.postMessage({ type: 'reveal', line: totalLines[c], quiet: true });
                    });
                }
                foot.append(cell);
            });
            if (table !== null && totalLines.length > 0)
                label.addEventListener('mousedown', e => { if (e.button === 0) vscode.postMessage({ type: 'reveal', line: Math.min(...totalLines.filter(Boolean)), quiet: true }); });
        }
        draw();
    }

    // ---- the width of a column ----

    // The line at the right of a column's name: dragged, it makes the column wider or narrower;
    // double-clicked, as wide as the cells in view need.
    function grip(c) {
        const handle = el('div', 'grip');
        handle.addEventListener('mousedown', e => {
            if (e.button !== 0) return;
            e.preventDefault();
            e.stopPropagation();                // not a click on the column's name: the selection stays
            if (e.detail === 2) { fitAll(c); return; }
            const from = e.clientX, before = widths[c];
            const move = m => widen(c, before + (m.clientX - from) / zoom);
            const up = () => {
                window.removeEventListener('mousemove', move);
                window.removeEventListener('mouseup', up);
                document.body.classList.remove('resizing');
                keep(c);
            };
            document.body.classList.add('resizing');
            window.addEventListener('mousemove', move);
            window.addEventListener('mouseup', up);
        });
        handle.addEventListener('dblclick', e => e.stopPropagation());
        return handle;
    }

    // The line at the right of a name over the rows opened under a pivot's row: the same, for the source's columns. The
    // width is the column's under every row opened of that source, and kept as the grid's are (under the source's name
    // after ▸, which no table's name has).
    const DETAIL = '▸';
    function detailGrip(g, c) {
        const handle = el('div', 'grip');
        handle.addEventListener('mousedown', e => {
            if (e.button !== 0) return;
            e.preventDefault();
            e.stopPropagation();
            const d = opened.get(g);
            if (!d) return;
            // Double-clicked: as wide as it was shown at first (a column made narrow is given its width back). With all of
            // the grid selected from the corner, every column of these rows, as the grid's own names do (DESIGN.md §3.46).
            if (e.detail === 2) {
                const b = selection && bounds(selection);
                const all = b && b.r0 === 0 && b.r1 >= rows - 1 && b.c0 === 0 && b.c1 >= columns - 1;
                const cs = all ? d.header.map((_, k) => k) : [c];
                for (const k of cs) widenDetail(d, k, detailFit(d, k));
                keepDetail(d, ...cs);
                return;
            }
            const from = e.clientX, before = d.widths[c];
            const move = m => widenDetail(d, c, before + (m.clientX - from) / zoom);
            const up = () => {
                window.removeEventListener('mousemove', move);
                window.removeEventListener('mouseup', up);
                document.body.classList.remove('resizing');
                keepDetail(d, c);
            };
            document.body.classList.add('resizing');
            window.addEventListener('mousemove', move);
            window.addEventListener('mouseup', up);
        });
        handle.addEventListener('dblclick', e => e.stopPropagation());
        return handle;
    }
    function widenDetail(d, c, width) {
        const px = Math.round(Math.min(Math.max(width, 28), 4000));
        for (const [g, other] of opened) {
            if (other.source !== d.source || other.header[c] !== d.header[c]) continue;
            other.widths[c] = px;
            for (const row of body.querySelectorAll(`.row.detail[data-g="${g}"] .inset`)) if (row.children[c] && !row.children[c].classList.contains('more')) row.children[c].style.width = px + 'px';
        }
        resize();
    }
    function keepDetail(d, ...cs) {
        const key = DETAIL + d.source;
        const mine = keptWidths[key] = keptWidths[key] || {};
        for (const c of cs) mine[d.header[c]] = d.widths[c];
        vscode.postMessage({ type: 'widths', table: key, widths: mine });
    }
    // The width a column of the rows opened under a pivot's row is shown at, unless the reader gave it one: as wide as
    // its name and the rows that came need. A double click gives it back.
    function detailFit(d, c) {
        return pixels(Math.max(nameLetters(d.header[c]), ...d.rows.map(r => lettersOf(r.cells[c]))));
    }

    // The widths the reader has given to columns, by table ('' for a file) and by the column's name: they are
    // kept for when the file or the book is opened again (by name, so that a column that has moved keeps its own).
    let keptWidths = {};
    function useKept() {
        const mine = keptWidths[table || ''];
        if (mine) widths = widths.map((w, c) => mine[header[c] ?? ''] || w);
    }
    function keep(...cs) {
        if (chart) return;
        const mine = keptWidths[table || ''] = keptWidths[table || ''] || {};
        const named = cs.filter(c => header[c]);
        if (named.length === 0) return;
        for (const c of named) mine[header[c]] = widths[c];
        vscode.postMessage({ type: 'widths', table: table || '', widths: mine });
    }

    // A double click on the line at the right of a column's name: the column as wide as it needs. When it is one of
    // columns selected whole (by their names, or every one from the corner), each of them, as a spreadsheet does
    // (DESIGN.md §3.46).
    function fitAll(c) {
        const b = selection && bounds(selection);
        const whole = b && b.r0 === 0 && b.r1 >= rows - 1 && b.c0 <= c && c <= b.c1;
        const cs = whole ? Array.from({ length: b.c1 - b.c0 + 1 }, (_, i) => b.c0 + i) : [c];
        // (Measured first, all of them, then widened: a column widened before the next is measured may move that one
        // out of the columns drawn.)
        const fits = cs.map(fitting);
        cs.forEach((k, i) => widen(k, fits[i]));
        keep(...cs);
    }

    // Gives a column a width, on the cells that are there: nothing is made again, so a drag is smooth.
    function widen(c, width) {
        widths[c] = Math.round(Math.min(Math.max(width, 28), 4000));
        const px = widths[c] + 'px';
        resize();
        head.children[c + 1].style.width = px;
        if (totals && foot.children[c + 1]) foot.children[c + 1].style.width = px;
        if (filterBar.children[c + 1]) filterBar.children[c + 1].style.width = px;
        // With only some of the columns drawn, those after this one have moved: the rows are drawn again.
        if (drawnFrom > 0 || drawnTo < columns - 1) { draw(); return; }
        for (const row of body.children) { const cell = drawnCell(row, c); if (cell) cell.style.width = px; }
    }

    // The columns that have cells now: a table of hundreds of columns has cells only for those in view
    // (and a few beside them); before them, each row has one empty box as wide as the columns left out.
    let drawnFrom = 0, drawnTo = -1;
    const drawnCell = (row, c) => c < drawnFrom || c > drawnTo ? null : row.children[c - drawnFrom + 2];

    // The width the column's name and its cells in view need.
    function fitting(c) {
        const name = head.children[c + 1];
        const measure = document.createElement('canvas').getContext('2d');
        measure.font = getComputedStyle(body).font;
        let most = 0;
        for (const row of body.children) {
            const cell = drawnCell(row, c);
            if (cell) { most = Math.max(most, measure.measureText(cell.textContent).width); continue; }
            // A column out of those drawn (a table of many columns has cells only for those in view): its text as it would
            // be drawn, from the row it is of. (All of them fitted at once from the corner reach such columns.)
            if (row.dataset.r === undefined || row.classList.contains('detail')) continue;
            const r = +row.dataset.r, at = place(r);
            if (at.d >= 0) continue;
            const data = at.d === -2 ? nodeOf(at.level, at.p) : isNewRow(r) ? null : cache.get(at.g);
            const text = data && !(levels && at.d !== -2 && c < levels.length - 1) && data.cells[c];
            if (text) most = Math.max(most, measure.measureText(text.replace(/\r?\n/g, '⏎')).width);
        }
        // The name is measured as it is laid out, all of it side by side: the ƒ of a calculated column, the name, its type
        // beside it, and the room the ▼ of its filter takes. A copy of it, as wide as what is in it, says how wide that is.
        // (Measured part by part, the name and its type each alone, the room for ƒ and for ▼ left out, a double click
        // made the column too narrow for its name: `定価 円 ▼` was cut.)
        const copy = name.cloneNode(true);
        copy.style.cssText = 'position: absolute; left: 0; top: 0; width: max-content; visibility: hidden; pointer-events: none;';
        head.append(copy);
        // (offsetWidth is in the grid's own pixels, as the widths are, whatever it is zoomed to; a pixel more for what it rounds away.)
        const named = copy.offsetWidth + 1;
        copy.remove();
        return Math.max(Math.ceil(most) + 22, named);
    }

    // Draws once for however many scrolls come before the next frame. A browser that holds its
    // frames back (a page it takes for hidden) must not leave the grid waiting for one for ever:
    // a timer draws if no frame came.
    function schedule() {
        if (frame) return;
        frame = 1;
        let done = false;
        const run = () => { if (done) return; done = true; frame = 0; draw(); };
        requestAnimationFrame(run);
        setTimeout(run, 80);
    }

    // The rows drawn when a place is at the top: those in the window, and a few over and under it.
    function drawnFor(top) {
        const first = Math.max(Math.floor(top) - 4, 0);
        return [first, Math.min(first + Math.ceil(view.clientHeight / ROW) + 8, rows - 1)];
    }

    // Asks for the rows drawn there that are not here. (Only a pivot with rows opened has rows on the page that are not
    // rows of the table.)
    function askFor(top) {
        const [first, last] = drawnFor(top);
        if (!vis) { fetch(first, last); return; }
        let low = Infinity, high = -1;
        for (let r = first; r <= last; r++) {
            const at = place(r);
            if (at.d === -1) { low = Math.min(low, at.g); high = Math.max(high, at.g); }
        }
        if (high >= low) fetch(low, high);
    }

    // Whether every row in the window is here, with a place at the top.
    function isHere(top) {
        const last = Math.min(Math.ceil(top + view.clientHeight / ROW), rows - 1);
        for (let r = Math.max(Math.floor(top), 0); r <= last; r++) {
            const at = place(r);
            if (at.d === -1 && !isNewRow(r) && !cache.has(at.g)) return false;
        }
        return true;
    }

    // Which place to draw: the one scrolled to, when its rows are here. Else the last one scrolled over whose rows have come
    // since, or what is drawn, stays in the window meanwhile. (The rows come in a few milliseconds, but not before the
    // next frame: drawn at once they were empty, and dragged by the scroll bar the grid was empty all the way.) Not for
    // longer than a moment: a grid that does not follow the hand looks stuck. DESIGN.md §11.388.
    const WAIT = 250;
    let drawnAt = null, awaited = [], waitingSince = 0;
    function toShow(here) {
        askFor(here);
        if (isHere(here)) { awaited = []; waitingSince = 0; return here; }
        for (let i = awaited.length - 1; i >= 0; i--) {
            if (!isHere(awaited[i])) continue;
            const come = awaited[i];
            awaited = [...awaited.slice(i + 1), here];
            waitingSince = performance.now();
            setTimeout(schedule, WAIT + 10);
            return come;
        }
        if (awaited.at(-1) !== here) awaited = [...awaited.slice(-30), here];
        if (waitingSince === 0) { waitingSince = performance.now(); setTimeout(schedule, WAIT + 10); }
        return drawnAt !== null && performance.now() - waitingSince < WAIT && isHere(drawnAt) ? drawnAt : here;
    }

    function draw() {
        hideTip();
        const here = topPlace(), shown = toShow(here);
        standIn = shown === here ? null : shown;
        drawnAt = shown;
        pane.style.top = head.offsetHeight + filterBar.offsetHeight + 'px';
        const [first, last] = drawnFor(shown);

        // Which columns are in view. A table of few columns has them all: nothing is then made again for a scroll sideways.
        let before = 0;
        drawnFrom = 0; drawnTo = columns - 1;
        if (columns > 60) {
            const from = view.scrollLeft, to = from + view.clientWidth - gutter;
            let x = 0, c = 0;
            while (c < columns - 1 && x + widths[c] <= from) x += widths[c++];
            let end = c, right = x;                     // c: the first column in view, and x where it starts
            while (end < columns - 1 && right + widths[end] < to) right += widths[end++];
            drawnFrom = Math.max(c - 3, 0);
            for (let k = drawnFrom; k < c; k++) x -= widths[k];
            before = x;
            drawnTo = Math.min(end + 3, columns - 1);
        }

        const fragment = document.createDocumentFragment();
        for (let r = first; r <= last; r++) {
            const at = place(r);
            if (at.d >= 0) { fragment.append(detailRow(r, at)); continue; }
            // A row that stands over others in a pivot's outline is what the pivot comes to for all of them.
            const node = at.d === -2;
            // (The row under the last holds nothing: not what a row that stood there held, before rows were deleted.)
            const data = node ? nodeOf(at.level, at.p) : isNewRow(r) ? null : cache.get(at.g);
            // Every other row of a table is a shade darker, to keep the eye on its row across many columns. Not in a
            // pivot: there the bands are those of the groups, and stripes would be read as more of them.
            const row = el('div', 'row' + (node ? ' node n' + Math.min(at.level, 3) : '') + (!canOpen && r % 2 === 1 ? ' alt' : '') + (data && data.state ? ' ' + data.state : ''));
            row.style.top = topOf(r) + 'px';
            row.dataset.r = r;

            // (A table of a book counts its rows down the left (`number`), and says where each is written when the number is
            // pointed at (`place`): the line in the file starts again in each file and skips what the table leaves out. The
            // grid of a CSV file has no `number`: there the line of the file is the count.)
            const number = el('div', 'num-cell', isNewRow(r) ? '+' : data && !node ? String(data.number ?? data.line ?? '') : '');
            if (data && !node && data.place) number.title = data.place;
            if (isNewRow(r)) { row.classList.add('new'); number.title = say('newRow'); }
            // (In the grid of a CSV file: marked by a book that is open, and it says which book and which table.)
            if (data && data.mark && !node) markLook(row, number, data, typeof data.mark === 'string' ? data.mark : data.place);
            // (The lines of the book whose condition keeps the row: the editor's cursor on one marks it. See paintLine.)
            if (data && data.of && !node) { row.dataset.bookLines = data.of.join(); row.classList.toggle('at-line', data.of.includes(bookLine)); }
            // (A row that is new since the reader last looked, as the server says with it: see changedOf.)
            if (data && data.fresh && !node) { row.classList.add('fresh'); number.title = [number.title, say('newSince', sinceOf())].filter(Boolean).join('\n'); }
            number.style.width = gutter + 'px';
            number.dataset.r = r;
            row.append(number);
            const gap = el('div', 'gap');
            gap.style.width = before + 'px';
            row.append(gap);

            for (let c = drawnFrom; c <= drawnTo; c++) {
                let text = data ? (data.cells[c] ?? '') : '';
                // In an outline the outer names are said once, on the row that stands over: not again on every row under it.
                if (levels && !node && c < levels.length - 1) text = '';
                if (text.includes('\n')) text = text.replace(/\r?\n/g, '⏎');
                // (A cell the book leaves out, `exclude`: the server says it `~~15.13 s~~`; shown struck through, as it is
                // written in the file and not used. DESIGN.md §11.201.)
                const struck = text.length > 4 && text.startsWith('~~') && text.endsWith('~~');
                if (struck) text = text.slice(2, -2);
                const cell = el('div', 'cell k-' + (kinds[c] || 'data') + (numbers[c] ? ' num' : '') + (struck ? ' excluded' : ''), text);
                cell.style.width = widths[c] + 'px';
                cell.dataset.r = r;
                cell.dataset.c = c;
                if (data && c >= data.cells.length) cell.classList.add('none');     // the row is shorter than the header
                // In a pivot, the columns its rows are grouped by: each marked by how far out it is (the first is outermost).
                if (canOpen && kinds[c] === 'key') cell.classList.add('g' + Math.min(c + 1, 3));
                const error = data && data.errors && data.errors[c];
                if (error) { cell.classList.add('err'); cell.title = error; }
                // (A cell the data changed since the reader last looked: it says what it showed then.)
                const was = data && data.was && !node ? data.was[c] : undefined;
                if (was !== undefined) { cell.classList.add('changed'); cell.title = [wasSaid(was), cell.title].filter(Boolean).join('\n'); }
                // (A cell of a book's table that says a place, as a column of `at` does: pressed with Ctrl, the file of
                // the book is opened at that line. See PLACE.)
                if (book && !node && text.length <= 300 && PLACE.test(text)) { cell.classList.add('place'); cell.dataset.place = text; cell.title = [cell.title, say('placeGo')].filter(Boolean).join('\n'); }
                // A row of a pivot opens: the mark before its name shows the rows behind it, and hides them again.
                if (node && c === at.level - 1) {
                    const shut = closed.has(at.level + ':' + at.p);
                    const twist = el('span', 'twist', shut ? '▸' : '▾');
                    twist.dataset.node = at.level + ':' + at.p;
                    twist.title = say(shut ? 'expandRows' : 'collapseRows');
                    cell.prepend(twist);
                } else if (canOpen && !node && c === (levels ? levels.length - 1 : 0) && data) {
                    const twist = el('span', 'twist', opened.has(at.g) ? '▾' : '▸');
                    twist.dataset.g = at.g;
                    twist.title = say(opened.has(at.g) ? 'collapse' : 'expand');
                    cell.prepend(twist);
                }
                row.append(cell);
            }
            fragment.append(row);
        }
        body.replaceChildren(fragment);
        drawnBase = topOf(0);
        if (gliding) gliding.follow();
        if (typing && selection) placeBox();         // the box typed into stays, over the rows drawn anew
        paint();
        if (typing && !selection) finish(true, 0, 0, false);        // (other rows are shown now, or another table)
    }

    // Marks the selection and the editor's row on the cells that are there, without making them
    // again. A cell that is made again between the two clicks of a double click is, to the browser,
    // not the cell that was clicked first: there is then no double click (so none reached the editor).
    function paint() {
        const rect = selection && bounds(selection);
        // One row selected that is bookmarked: the status bar says what it is bookmarked as (DESIGN.md §3.47), once for the row.
        const one = selection && selection.r0 === selection.r1 ? selection.r1 : -1;
        if (one !== toldRow) {
            const info = one >= 0 ? body.querySelector(`.row[data-r="${one}"]:not(.detail)`)?.markInfo : null;
            if (info) { toldRow = one; showMessage('★ ' + markLines(info).join(' · '), false); }
            else if (one < 0 || body.querySelector(`.row[data-r="${one}"]`)) toldRow = one;
        }
        // (While the frame grows over what is newly marked, the cells wait unmarked: else they stood marked before the
        // frame got there. The names of the columns are lit at once, where the press was.)
        const marked = growing ? null : rect;
        const focused = detailPageRow(detailAt);
        for (const row of body.children) {
            const r = +row.dataset.r;
            const inRows = !!marked && r >= marked.r0 && r <= marked.r1;
            row.classList.toggle('at', r === cursorRow);
            // Rows shown under a pivot's row are not cells of the table: one of them has the focus, or none.
            if (row.classList.contains('detail')) { row.classList.toggle('focused', r === focused); row.firstChild.classList.toggle('on', r === focused); continue; }
            row.firstChild.classList.toggle('on', inRows);
            for (let c = drawnFrom; c <= drawnTo; c++) {
                const cell = drawnCell(row, c);
                if (!cell) break;
                const inside = inRows && c >= marked.c0 && c <= marked.c1;
                cell.classList.toggle('sel', inside);
                // The edges of what is marked, for the line drawn round it.
                cell.classList.toggle('et', inside && r === marked.r0);
                cell.classList.toggle('eb', inside && r === marked.r1);
                cell.classList.toggle('el', inside && c === marked.c0);
                cell.classList.toggle('er', inside && c === marked.c1);
                cell.classList.toggle('act', !growing && !!selection && r === selection.r1 && c === selection.c1);
            }
        }
        head.querySelectorAll('.cell').forEach(cell => cell.classList.toggle('on', !!rect && +cell.dataset.c >= rect.c0 && +cell.dataset.c <= rect.c1));
        describe();
    }

    function fetch(first, last) {
        if (last < first) return;
        for (let page = Math.floor(first / PAGE); page <= Math.floor(last / PAGE); page++) {
            if (asked.has(page)) continue;
            asked.add(page);
            send('rows', { from: page * PAGE, count: PAGE });
        }
    }

    view.addEventListener('scroll', schedule);
    window.addEventListener('resize', schedule);

    // ---- the selection ----

    function bounds(s) {
        return { r0: Math.min(s.r0, s.r1), r1: Math.max(s.r0, s.r1), c0: Math.min(s.c0, s.c1), c1: Math.max(s.c0, s.c1) };
    }

    function clamp(s) {
        if (rows === 0 || columns === 0) return null;
        const row = r => Math.min(Math.max(r, 0), rows - 1), column = c => Math.min(Math.max(c, 0), columns - 1);
        return { r0: row(s.r0), c0: column(s.c0), r1: row(s.r1), c1: column(s.c1) };
    }

    // The frame glides to the cell selected, however it came to be (a press, a key, a link, a mark gone to: DESIGN.md
    // §11.82), from the cell or the block that was marked (the part of it in sight). Not while a block is being drawn out
    // with the mouse, nor to a block (Shift, a row's number, all: they are marked at once; a column's name grows its own).
    // (`from`: where it was, taken by the caller before it scrolled the grid across, which takes it out of sight.)
    function select(r0, c0, r1, c1, from = markedBox()) {
        // (A frame still on its way stops: the line of the cell gone to was hidden until it was done, though it was far off.)
        if (gliding) gliding.done();
        selection = clamp({ r0, c0, r1, c1 });
        detailAt = null;
        paint();
        if (from && selection.r0 === selection.r1 && selection.c0 === selection.c1) glide(from);
    }

    // Where what is marked is drawn, for the frame to glide from: the active cell, or the part in sight of a block. Null:
    // nothing is marked, a block is being drawn out, a key is held down, or it is not drawn.
    function markedBox() {
        const was = selection && bounds(selection);
        if (!was || dragging || glideOff) return null;
        return was.r0 === was.r1 && was.c0 === was.c1 ? cellBox(selection.r1, selection.c1) : sightBox(was);
    }

    function block() {
        const b = bounds(selection);
        return { firstRow: b.r0, firstColumn: b.c0, lastRow: b.r1, lastColumn: b.c1 };
    }

    // Brings a cell into view; column -1 leaves the sideways scroll alone. With a margin, so many rows are seen beside
    // it too, above and below (fewer when few rows are seen): a row gone to is seen with the rows around it.
    function bringIntoView(row, column, margin = 0) {
        // In rows, not pixels: when the rows are spread over a shorter page, a pixel is not a fixed part of a row.
        const area = rowsHeight() / ROW, visible = wholeRows();
        // The rows wholly seen (DESIGN.md §11.85): scrolled by the wheel, the grid can stop partway through a row, the row
        // at the top then mostly under the names. Taken as seen (the place rounded down), ↑ onto it scrolled nothing, and
        // the frame went under the names.
        const at = topPlace();
        const first = Math.ceil(at - 0.05), last = Math.max(first, Math.floor(at + area + 0.05) - 1);
        const room = Math.min(margin, Math.floor((visible - 1) / 4));
        let to = row < first + room ? row - room : row > last - room ? row - visible + 1 + room : -1;
        if (to !== -1) to = Math.max(0, Math.min(to, rows - visible));
        if (to !== -1 && Math.abs(at - to) < 0.05) to = -1;
        if (to >= 0) goTop(to);
        if (column < 0) return;
        const left = widths.slice(0, column).reduce((a, b) => a + b, 0);
        if (left < view.scrollLeft) view.scrollLeft = left;
        else if (left + widths[column] > view.scrollLeft + view.clientWidth - gutter) view.scrollLeft = left + widths[column] - view.clientWidth + gutter;
    }

    // A column brought into the window from the list of the columns over the grid: scrolled across only (the rows stay).
    // (Its name is not lit as well: the name of the active cell's column is lit already, and stays so.)
    // The active cell goes to the column too, in its row, the frame gliding there (from where it was: the place is taken
    // before the scroll, in the grid's own pixels, which the scroll does not change).
    function showColumn(column) {
        if (column < 0 || column >= columns) return;
        const from = markedBox();
        const left = widths.slice(0, column).reduce((a, b) => a + b, 0);
        const room = view.clientWidth - gutter;
        if (left < view.scrollLeft || widths[column] > room) view.scrollLeft = left;
        else if (left + widths[column] > view.scrollLeft + room) view.scrollLeft = left + widths[column] - room;
        draw();
        // The row: the active cell's while it is in sight; else (none selected yet, its row scrolled away, or the row to
        // type a new one into) the first row in sight. Never no frame at all: a press that moved
        // no frame seemed half taken.
        const { top, seen } = sight(), held = rows - (isNewRow(rows - 1) ? 1 : 0);
        if (held > 0) {
            const now = selection ? selection.r1 : -1;
            const r = now >= top && now < top + seen && now < held ? now : Math.min(top, held - 1);
            select(r, column, r, column, from);
        }
        view.focus();
    }

    // The rows in sight: the first wholly seen (one half under the names would show half a frame), and how many are seen.
    function sight() {
        return { top: Math.ceil(topPlace() - 0.05), seen: wholeRows() };
    }

    // Where the part in sight of a block is drawn (as cellBox). Null: none of it is.
    function sightBox(b) {
        const { top, seen } = sight();
        const r0 = Math.max(b.r0, top), r1 = Math.min(b.r1, top + seen - 1, rows - 1);
        const c0 = Math.max(b.c0, drawnFrom), c1 = Math.min(b.c1, drawnTo);
        if (r1 < r0 || c1 < c0) return null;
        const a = cellBox(r0, c0), z = cellBox(r1, c1);
        return a && z ? { left: a.left, top: a.top, width: z.left + z.width - a.left, height: z.top + z.height - a.top } : null;
    }

    // Where a cell is drawn in the pane, in the grid's own pixels (whatever it is zoomed to). Null: it is not drawn.
    function cellBox(r, c) {
        const row = body.querySelector(`.row[data-r="${r}"]:not(.detail)`);
        const cell = row && row.querySelector(`.cell[data-c="${c}"]`);
        return cell ? { left: row.offsetLeft + cell.offsetLeft, top: row.offsetTop + cell.offsetTop, width: cell.offsetWidth, height: cell.offsetHeight } : null;
    }

    // The frame of the active cell glides from a place to where it is now (DESIGN.md §11.73): a frame of its own over the
    // rows, moved by a transition, while the cell's own line waits hidden; at the end it goes, and the cell's line is
    // seen. (Not while the reader asks the system for less motion; not to a cell that is not drawn.)
    // To a block (a column pressed by its name: `to` the part of it in sight), the frame grows over it, filled as what is
    // marked is, and the cells are marked when it is there.
    // (Where the first row is drawn in the pane, or would be: the rows are put anew at each scroll. The frame follows them: it went on to where the row had been, a row past the bottom of
    // the window, and the cell was seen a row above. DESIGN.md §11.384.)
    let gliding = null, growing = false, glideOff = false, drawnBase = 0;
    window.addEventListener('keyup', () => { glideOff = false; });
    function glide(from, to = selection && cellBox(selection.r1, selection.c1), block = false) {
        if (!selection || window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
        if (!to || (to.left === from.left && to.top === from.top && to.width === from.width && to.height === from.height)) return;
        if (gliding) gliding.done();
        const frame = el('div', 'glide' + (block ? ' block' : ''));
        if (block) { growing = true; paint(); }
        // (Beside the rows, not among them: the rows are put anew as the grid scrolls, and each child of theirs is a row.
        // In the pane the rows are drawn in, which does not scroll: follow() moves it as they are.)
        const put = box => { frame.style.left = box.left + 'px'; frame.style.top = box.top + 'px'; frame.style.width = box.width + 'px'; frame.style.height = box.height + 'px'; };
        put(from);
        pane.append(frame);
        view.classList.add('gliding');
        void frame.offsetWidth;
        put(to);
        const done = () => { if (gliding !== state) return; gliding = null; frame.remove(); view.classList.remove('gliding'); if (growing) { growing = false; paint(); } };
        const base = drawnBase;
        const state = { done, follow: () => { frame.style.marginTop = drawnBase - base + 'px'; } };
        gliding = state;
        frame.addEventListener('transitionend', done, { once: true });
        setTimeout(done, 400);
    }

    function cellOf(target) {
        const node = target.closest ? target.closest('#body .cell, #body .num-cell') : null;
        if (!node) return null;
        return { r: +node.dataset.r, c: node.dataset.c === undefined ? -1 : +node.dataset.c, node };
    }

    body.addEventListener('mousedown', e => {
        // The mark before a pivot row's name: opens the row, or closes it.
        if (e.target.classList && e.target.classList.contains('twist')) {
            if (e.button === 0) { if (e.target.dataset.node) toggleNode(e.target.dataset.node); else toggle(+e.target.dataset.g); }
            e.preventDefault();
            e.stopPropagation();
            return;
        }
        // A row shown under a pivot's row is a row of the source: pressed twice, it is shown where it is written.
        // Pressed once, it has the focus (the keys go along those rows from it; the right button marks it).
        const under = e.target.closest ? e.target.closest('.row.detail') : null;
        if (under) {
            const part = e.target.closest('.part[data-source]');
            if (part && e.detail === 2) vscode.postMessage({ type: 'jump', table: part.dataset.table, row: +part.dataset.source, column: +part.dataset.sc });
            else if (e.button === 0 || e.button === 2) { view.focus(); focusDetail(place(+under.dataset.r)); }
            e.preventDefault();
            return;
        }
        const at = cellOf(e.target);
        if (!at || e.button !== 0) return;
        view.focus();
        // A cell that says a place, pressed with Ctrl (⌘): the file of the book is opened at that line. The cell is
        // selected as by any press.
        if ((e.ctrlKey || e.metaKey) && e.detail === 1 && at.node.dataset.place) vscode.postMessage({ type: 'openPlace', place: at.node.dataset.place });
        // The second press of a double click: show the cell in the editor. Taken from the press
        // itself, which says it is the second, so it does not depend on the cell being the same element.
        if (e.detail === 1 && at.c >= 0 && !e.shiftKey) point(at.c);
        if (e.detail === 2 && at.c >= 0) {
            clearTimeout(pointing);
            if (typed(at.c)) type(at.r, at.c); else send('jump', { row: at.r, column: at.c });
            e.preventDefault();
            return;
        }
        if (at.c < 0) {
            // A row's number selects the row; with Shift, from the active row to it.
            select(e.shiftKey && selection ? selection.r0 : at.r, 0, at.r, columns - 1);
        } else if (e.shiftKey && selection) {
            select(selection.r0, selection.c0, at.r, at.c);
        } else {
            // (The frame glides from the active cell to the cell pressed: see select.)
            select(at.r, at.c, at.r, at.c);
        }
        dragging = true;
        e.preventDefault();
    });

    body.addEventListener('mousemove', e => {
        const at = cellOf(e.target);
        if (dragging && selection && at) {
            const c = at.c < 0 ? columns - 1 : at.c;
            if (at.r !== selection.r1 || c !== selection.c1) select(selection.r0, selection.c0, at.r, c);
            return;
        }
        // Resting on a cell of the rows opened under a pivot's row whose value does not fit (cut off, or of several
        // lines): the whole of it.
        const part = e.target.closest && e.target.closest('.row.detail .part');
        if (part) { cutTip(part); return; }
        // Resting on a calculated cell of a book asks how it came out.
        if (!at || at.c < 0 || (kinds[at.c] !== 'computed' && kinds[at.c] !== 'cell')) { hideTip(); return; }
        const anchor = `${at.r},${at.c}`;
        if (tip.dataset.anchor === anchor) return;
        hideTip();
        tip.dataset.anchor = anchor;
        tipTimer = setTimeout(() => {
            tipId++;
            send('explain', { id: tipId, row: at.r, column: at.c });
        }, 450);
    });

    body.addEventListener('mouseleave', hideTip);
    window.addEventListener('mouseup', () => { dragging = false; });

    // ---- nearer and farther, and moved by the hand ----

    // Ctrl and the wheel: the grid (and the texts with it) larger or smaller, what is under the pointer staying under it.
    // Ctrl+0: as it was. The menus and the notes are not part of it: they stay the size the editor's are.
    let zoom = 1;
    function zoomTo(next, x, y) {
        next = Math.min(Math.max(next, 0.3), 4);
        if (Math.abs(next - 1) < 0.04) next = 1;
        if (next === zoom) return;
        // What is under the pointer, in the places of what is scrolled (they are not made larger: the box is).
        const box = view.getBoundingClientRect();
        const inside = x >= box.left && x <= box.right && y >= box.top && y <= box.bottom;
        const px = inside ? x - box.left : box.width / 2, py = inside ? y - box.top : box.height / 2;
        const atX = view.scrollLeft + px / zoom, atY = view.scrollTop + py / zoom;
        zoom = next;
        document.documentElement.style.setProperty('--zoom', String(zoom));
        // (The texts over the tabs are made larger and smaller with the grid, and are as tall as that makes them: folded
        // away, they stay away, by as much as they are tall now. Left as they were slid, a part of them came back into sight.)
        slideHead(headGone);
        const after = view.getBoundingClientRect();
        view.scrollLeft = atX - (inside ? x - after.left : after.width / 2) / zoom;
        view.scrollTop = atY - (inside ? y - after.top : after.height / 2) / zoom;
        schedule();
        drawMarkRuler();
        showMessage(Math.round(zoom * 100) + '%', false);
        vscode.postMessage({ type: 'zoomed', zoom });
    }
    // The wheel over the tabs scrolls them sideways: they have no other way to go (they do not scroll up and down), and
    // a reader with many tables need not hold Shift for it. (Shift and the wheel, and a wheel that turns sideways, go
    // as the page has them; Ctrl and the wheel make the grid larger or smaller, below.)
    tabs.addEventListener('wheel', e => {
        if (e.ctrlKey || e.metaKey || e.shiftKey || e.deltaY === 0 || Math.abs(e.deltaX) > Math.abs(e.deltaY)) return;
        if (tabs.scrollWidth <= tabs.clientWidth) return;
        const step = e.deltaMode === 1 ? e.deltaY * 16 : e.deltaMode === 2 ? e.deltaY * tabs.clientWidth : e.deltaY;
        tabs.scrollLeft += step;
        e.preventDefault();
    }, { passive: false });
    window.addEventListener('wheel', e => {
        if (!e.ctrlKey && !e.metaKey) return;
        e.preventDefault();
        // Over a chart: the chart nearer and farther, at the pointer.
        // (Bars lying are made taller: their rows go down.)
        if (chart && chartBox.contains(e.target) && chart.kind !== 'pie' && !chartBox.classList.contains('numbers')) { scaleChart(e.deltaY < 0, e); return; }
        // (A pie is drawn whole in its frame, and its parts say their numbers: it is not looked at nearer.)
        if (chart && chartBox.contains(e.target) && chart.kind === 'pie' && !chartBox.classList.contains('numbers')) return;
        zoomTo(zoom * Math.pow(1.1, e.deltaY < 0 ? 1 : -1), e.clientX, e.clientY);
    }, { passive: false });
    window.addEventListener('keydown', e => {
        if ((e.ctrlKey || e.metaKey) && e.key === '0' && chart && chartScale) { chartScale = null; drawChart(); showMessage('100%', false); e.preventDefault(); }
        else if ((e.ctrlKey || e.metaKey) && e.key === '0' && zoom !== 1) { zoomTo(1, -1, -1); e.preventDefault(); }
        // Ctrl+Shift+Up and Down, on a chart: the kind before, the kind after. At the first and at the last it stays
        // (the order has two ends, so that a reader knows where in it the chart is).
        // Ctrl+Shift+Left and Right, on a chart: the colors before, the colors after (the book's line is written).
        // Alt+Home and Alt+End: the first and the last marked row (as Home and End go to the ends; Alt goes by marks).
        if (book && !chart && !page && e.altKey && !e.ctrlKey && !e.metaKey && (e.key === 'Home' || e.key === 'End')) {
            // In a pivot with a row opened: the first and the last row under it (a pivot marks no rows of its own).
            if (canOpen && opened.size > 0 && detailEnd(e.key === 'Home')) { view.focus(); e.preventDefault(); e.stopPropagation(); return; }
            const marking = shownTable();
            if (marking && marking.marks) {
                send('nextMark', e.key === 'Home' ? { row: -1, back: false } : { row: rows, back: true });
                e.preventDefault();
                e.stopPropagation();
                return;
            }
        }
        // Alt+PageDown and Alt+PageUp: the next and the last row bookmarked by its line (`mark at`), past those a condition marks.
        if (book && !chart && !page && e.altKey && !e.ctrlKey && !e.metaKey && (e.key === 'PageDown' || e.key === 'PageUp')) {
            const marking = shownTable();
            if (marking && marking.marks) { send('nextMark', { row: selection ? selection.r1 : -1, back: e.key === 'PageUp', named: true }); e.preventDefault(); e.stopPropagation(); return; }
        }
        if (book && !chart && !page && e.altKey && !e.ctrlKey && !e.metaKey && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) {
            const marking = shownTable();
            // (Not on to the grid: there the arrow moved the selection by a row as well. Hidden while a marked row was gone
            // to, it was left alone at the first and the last, where none is: the selection went on a row at a time.)
            if (marking && marking.marks) { send('nextMark', { row: selection ? selection.r1 : -1, back: e.key === 'ArrowUp' }); e.preventDefault(); e.stopPropagation(); return; }
        }
        if (chart && !chartBox.classList.contains('numbers') && (e.ctrlKey || e.metaKey) && e.shiftKey && !e.altKey && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) {
            vscode.postMessage({ type: 'chartLook', chart: chart.name, what: 'colors', step: e.key === 'ArrowRight' ? 1 : -1 });
            e.preventDefault();
            e.stopPropagation();
        }
        if (chart && (e.ctrlKey || e.metaKey) && e.shiftKey && !e.altKey && (e.key === 'ArrowUp' || e.key === 'ArrowDown')) {
            // (Past a kind it cannot be: to the next it can, or nowhere.)
            const kinds = CHART_KINDS.filter(k => k === chart.kind || canBe(chart, k));
            const at = Math.max(kinds.indexOf(chart.kind), 0), to = kinds[Math.max(0, Math.min(at + (e.key === 'ArrowDown' ? 1 : -1), kinds.length - 1))];
            if (to !== chart.kind) vscode.postMessage({ type: 'chartSet', chart: chart.name, kind: to });
            e.preventDefault();
            e.stopPropagation();
        }
    }, true);

    // Held by the wheel's button and moved: the grid goes with the hand. (The left button marks cells, as in any
    // spreadsheet; sideways, Shift and the wheel scroll.)
    let held = null;
    window.addEventListener('blur', () => { held = null; view.classList.remove('held'); });
    view.addEventListener('mousedown', e => {
        if (e.button !== 1) return;
        held = { x: e.clientX, y: e.clientY, left: view.scrollLeft, top: view.scrollTop };
        view.classList.add('held');
        e.preventDefault();
        e.stopPropagation();
    }, true);
    window.addEventListener('mousemove', e => {
        if (!held) return;
        view.scrollLeft = held.left - (e.clientX - held.x) / zoom;
        view.scrollTop = held.top - (e.clientY - held.y) / zoom;
    });
    window.addEventListener('mouseup', () => {
        if (!held) return;
        held = null;
        view.classList.remove('held');
    });


    // Where Ctrl and an arrow go along a line of cells: the same rule as GridMoves.Edge on the server (DESIGN.md §11.66).
    function edge(place, step, count, empty) {
        if (count <= 0) return 0;
        place = Math.min(Math.max(place, 0), count - 1);
        const end = step > 0 ? count - 1 : 0, next = place + step;
        if (place === end || next < 0 || next >= count) return end;
        if (!empty(place) && !empty(next)) {
            for (let at = next; ; at += step) { const after = at + step; if (after < 0 || after >= count || empty(after)) return at; }
        }
        for (let at = next; at >= 0 && at < count; at += step) if (!empty(at)) return at;
        return end;
    }
    let edgeAsked = 0, edgeWaiting = null;
    // Only the start of a large file is here, the rest still being read; and where Ctrl+End went meanwhile, the last row
    // of the start: gone on from, to the last row of all, when all of it is read (DESIGN.md §11.382).
    let onlyStart = false, endWaiting = null;
    // The table's last row: not the empty row under it to type a new one into.
    function lastRow() { return rows - 1 - (isNewRow(rows - 1) ? 1 : 0); }
    // The active cell moved to a cell (with Shift, the block grown to it from where it started).
    function moveTo(r, c, extend) {
        const next = clamp({ r0: 0, c0: 0, r1: r, c1: c });
        if (extend) select(selection.r0, selection.c0, next.r1, next.c1);
        else select(next.r1, next.c1, next.r1, next.c1);
        bringIntoView(next.r1, next.c1);
    }

    view.addEventListener('keydown', gridKey);
    // The keys are the grid's too when nothing on the page has them: VS Code, bringing the grid to the front (a tab gone to,
    // Ctrl+PageDown with one tab), gives them to the page and not to the grid, and no key moved the cell until it was
    // pressed. (Not from under a menu or a dialog; and text marked with the mouse is copied, or marked further, as text.)
    // DESIGN.md §11.387.
    document.body.addEventListener('keydown', e => {
        if (e.target !== document.body || e.defaultPrevented) return;
        if (document.querySelector('#menu:not([hidden]), #context:not([hidden]), #dialog:not([hidden]), #tabsMenu:not([hidden]), #files:not([hidden])')) return;
        if ((e.shiftKey || (e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'c') && !window.getSelection().isCollapsed) return;
        view.focus();
        if (document.activeElement === view) gridKey(e);       // (else no grid is shown: a chart, a page)
    });

    function gridKey(e) {
        // (A key held down moves the cell as fast as it repeats: there the frame jumps, as gliding it would lag behind.)
        glideOff = e.repeat;
        const command = e.ctrlKey || e.metaKey;
        const key = e.key.length === 1 ? e.key.toLowerCase() : e.key;
        // Ctrl+PageUp and Ctrl+PageDown go to the editor beside, in VS Code, which hears them as well: not a page of rows too.
        if (command && (key === 'PageUp' || key === 'PageDown')) return;
        if (detailAt && !command && !e.altKey && !e.shiftKey && detailKey(e)) { e.preventDefault(); return; }
        if (!selection) {
            if (command && key === 'a') { select(0, 0, rows - 1, columns - 1); e.preventDefault(); return; }
            const arrow = key.startsWith('Arrow'), jump = ['Home', 'End', 'PageUp', 'PageDown'].includes(key) || arrow && command;
            if (rows === 0 || columns === 0 || !(arrow || jump || key === 'Tab')) return;
            select(firstVisible(), 0, firstVisible(), 0);
            // (A key that jumps goes on from there. Left to the browser, Ctrl+End scrolled to the last row and no cell
            // had the frame. DESIGN.md §11.386.)
            if (!jump) { e.preventDefault(); return; }
        }

        const page = Math.max(Math.floor(view.clientHeight / ROW) - 2, 1);
        // Ctrl and an arrow go as a spreadsheet's do: to the end of the run of cells with something in them, or to the
        // next one with something in it (DESIGN.md §11.66). Down a column the rows may not be here: the extension finds it.
        // (The rows of a pivot's outline, or opened under its rows, are not the table's: to the first or the last, as before.)
        if (command && !e.altKey && (key === 'ArrowUp' || key === 'ArrowDown') && !vis && !levels && selection.r1 < tableRows) {
            const step = key === 'ArrowDown' ? 1 : -1;
            edgeWaiting = { id: ++edgeAsked, r: selection.r1, c: selection.c1, step, extend: e.shiftKey };
            send('edge', { id: edgeAsked, row: selection.r1, column: selection.c1, step });
            e.preventDefault();
            return;
        }
        if (command && !e.altKey && (key === 'ArrowLeft' || key === 'ArrowRight') && !vis && !levels && cache.get(selection.r1)) {
            const cells = cache.get(selection.r1).cells;
            moveTo(selection.r1, edge(selection.c1, key === 'ArrowRight' ? 1 : -1, columns, c => c >= cells.length || !cells[c]), e.shiftKey);
            e.preventDefault();
            return;
        }
        const moves = {
            ArrowUp: [command ? -rows : -1, 0], ArrowDown: [command ? rows : 1, 0],
            ArrowLeft: [0, command ? -columns : -1], ArrowRight: [0, command ? columns : 1],
            PageUp: [-page, 0], PageDown: [page, 0],
            Home: [command ? -rows : 0, -columns], End: [command ? rows : 0, columns],
        };
        const move = moves[key];
        if (key === 'Tab' && !command) {
            const [r, c] = tab(selection.r1, selection.c1, e.shiftKey);
            select(r, c, r, c);
            bringIntoView(r, c);
        } else if (move) {
            // The keys that jump (PageDown, Ctrl+End, Ctrl+↓ where it goes to the last row) stop at the table's last row,
            // not at the empty row under it to type a new one into, over the totals (DESIGN.md §11.86). ↓ goes on to it.
            const held = lastRow();
            const jumps = key === 'PageDown' || command && (key === 'End' || key === 'ArrowDown');
            const r1 = jumps && selection.r1 <= held ? Math.min(selection.r1 + move[0], held) : selection.r1 + move[0];
            const next = clamp({ r0: 0, c0: 0, r1, c1: selection.c1 + move[1] });
            // With Shift the block grows from where it started; without, the active cell moves alone.
            if (e.shiftKey) select(selection.r0, selection.c0, next.r1, next.c1);
            else select(next.r1, next.c1, next.r1, next.c1);
            bringIntoView(next.r1, next.c1);
            if (onlyStart && jumps && command) endWaiting = { r: next.r1, c: next.c1, extend: e.shiftKey };
        } else if (command && key === 'a') {
            select(0, 0, rows - 1, columns - 1);
        } else if (command && (key === 'c' || key === 'x')) {
            send('copy', { block: block(), cut: key === 'x' });
        } else if (command && key === 'v') {
            const b = bounds(selection);
            send('paste', { row: b.r0, column: b.c0, rows: b.r1 - b.r0 + 1, columns: b.c1 - b.c0 + 1 });
        } else if (key === 'Delete' || key === 'Backspace') {
            send('clear', { block: block() });
        } else if (typed(selection.c1) && key === 'Enter') {
            // As in a spreadsheet: Enter goes to the cell below (Shift: above) and types nothing; after Tabs, below the
            // cell they started from. F2 is the key that opens a cell.
            const next = clamp({ r0: 0, c0: 0, r1: selection.r1 + (e.shiftKey ? -1 : 1), c1: entered(selection.r1, selection.c1) });
            select(next.r1, next.c1, next.r1, next.c1);
            bringIntoView(next.r1, next.c1);
        } else if (key === 'Enter' || key === 'F2') {
            if (typed(selection.c1)) type(selection.r1, selection.c1); else send('jump', { row: selection.r1, column: selection.c1 });
        } else if (key === 'Escape') {
            select(selection.r1, selection.c1, selection.r1, selection.c1);
        } else {
            // A letter, a digit, or the first key of an input method: typing starts, in place of what the cell held.
            // The key is not held back: it goes into the box, which has the keys by then.
            if (typed(selection.c1) && !command && !e.altKey && (e.key.length === 1 || e.key === 'Process')) type(selection.r1, selection.c1, '');
            return;
        }
        e.preventDefault();
    }

    // ---- showing only some rows ----

    // A box under each column's name. What is typed there is asked of the column: plain text is
    // "contains"; =x, !=x, >x, >=x, <x, <=x compare; = alone is an empty cell.
    function buildFilters() {
        markFilters();
        // A box that is being typed in stays as it is: the table is shown anew for every letter (a book's table is sent again).
        if (filterable && filterBar.contains(document.activeElement) && filterBar.children.length === columns + 1) return;
        filterBar.replaceChildren();
        if (!filterable) { filterBar.hidden = true; return; }
        const clear = el('div', 'num-cell', '✕');
        clear.style.width = gutter + 'px';
        clear.title = say('clearFilters');
        clear.addEventListener('mousedown', e => {
            e.preventDefault();
            filterTexts = [];
            filterValues = [];
            buildFilters();
            filterBar.hidden = true;
            applyFilters(0);
            view.focus();
        });
        filterBar.append(clear);
        for (let c = 0; c < columns; c++) {
            const box = document.createElement('input');
            box.className = 'cell';
            box.style.width = widths[c] + 'px';
            box.value = filterTexts[c] || '';
            box.spellcheck = false;
            box.title = say('filterHint');
            box.addEventListener('input', () => { filterTexts[c] = box.value; applyFilters(300); });
            box.addEventListener('keydown', e => {
                e.stopPropagation();
                if (e.isComposing || e.keyCode === 229) return;
                if (e.key === 'Enter') { applyFilters(0); e.preventDefault(); }
                else if (e.key === 'Escape') { view.focus(); e.preventDefault(); }
            });
            filterBar.append(box);
        }
    }

    // Asks for the rows that hold what the boxes say, a moment after the typing stops.
    function applyFilters(wait) {
        clearTimeout(filterTimer);
        filterTimer = setTimeout(() => {
            const filters = [];
            for (let column = 0; column < columns; column++) {
                const text = filterTexts[column] || '', values = filterValues[column];
                if (text.trim() || values) filters.push({ column, text, values });
            }
            send('filter', withRow({ filters }));       // the marks follow when the extension says which columns are filtered now
        }, wait);
    }

    function showFilters() {
        if (!filterable) return;
        filterBar.hidden = false;
        const box = filterBar.children[(selection ? selection.c1 : 0) + 1];
        if (box) { box.focus(); box.select(); }
    }

    // Puts the rows shown in the order of a column (null: the file's order again).
    function sortBy(column, descending) {
        sorted = column === null ? null : { column, descending };
        closeMenu();
        send('sort', withRow({ column, descending }));
        markFilters();
        view.focus();
    }

    // The mark of a column that has a filter is lit.
    function markFilters() {
        head.querySelectorAll('.drop').forEach((drop, c) => {
            const order = sorted && sorted.column === c;
            drop.classList.toggle('on', filtered.has(c) || !!order);
            // The mark tells the order too: up from the smallest, down from the largest.
            drop.textContent = order ? (sorted.descending ? '↓' : '↑') : '▼';
        });
    }

    // ---- the menu of a column: its filter, as a spreadsheet has it ----

    const menu = el0('div', 'menu');
    menu.hidden = true;
    document.body.append(menu);
    let menuItems = [];     // { value, shown, count, box, label }

    function closeMenu() {
        menu.hidden = true;
        submenu.hidden = true;
        formatMenu.hidden = true;
        menuColumn = -1;
        menuId++;
    }

    // Whose columns the menu filters and sorts (`menuFor`): the grid's own, the table shown (this), or the rows under the
    // opened rows of a pivot (detailMenu). Each says what its columns are filtered by now (texts, values, sorted), the
    // name of a column, what is done when the filters change (apply), how it is sorted, and where the values of a column
    // are asked for (ask); `book`: the order can be written into the book.
    const gridMenu = {
        get texts() { return filterTexts; },
        get values() { return filterValues; },
        get sorted() { return sorted; },
        name: c => header[c] || say('column', c + 1),
        apply() { if (!filterBar.hidden) buildFilters(); applyFilters(0); },
        sort: (c, descending) => sortBy(c, descending),
        ask: (id, c) => send('values', { id, column: c }),
        book: true,
    };

    // Opens under a column's name: a condition to type, and the values the column holds to choose from.
    function openMenu(c, under, target = gridMenu) {
        menuFor = target;
        const filterTexts = target.texts, filterValues = target.values, sorted = target.sorted;
        menuColumn = c;
        menuId++;
        menuItems = [];
        menu.replaceChildren();

        const condition = document.createElement('input');
        condition.className = 'condition';
        condition.spellcheck = false;
        condition.placeholder = say('condition');
        condition.title = say('filterHint');
        condition.value = filterTexts[c] || '';

        const pick = document.createElement('input');
        pick.className = 'pick';
        pick.spellcheck = false;
        pick.placeholder = say('searchValues');
        // Typing here narrows the list to the values that hold it; the boxes of the others are left as they are.
        pick.addEventListener('input', () => {
            const text = pick.value.toLowerCase();
            // (As they are shown: a value the book masks is not to be guessed at here, DESIGN.md §11.121.)
            for (const item of menuItems) item.label.hidden = !!text && !item.shown.toLowerCase().includes(text);
        });

        const list = el('div', 'list');
        list.append(el('div', 'note', say('loading')));
        const note = el('div', 'note');
        note.hidden = true;

        const ok = el('button', 'ok', say('ok')), clear = el('button', null, say('clearColumn'));
        const apply = () => {
            filterTexts[c] = condition.value;
            // Every box ticked is no choice at all: the column is not asked about its values.
            // With part of the list in view (narrowed by typing), the ticked ones in view are the choice.
            const seen = menuItems.filter(item => !item.label.hidden);
            const all = menuItems.length > 0 && seen.length === menuItems.length && seen.every(item => item.box.checked);
            if (menuItems.length > 0) filterValues[c] = all ? undefined : seen.filter(item => item.box.checked).map(item => item.value);
            closeMenu();
            target.apply();
            view.focus();
        };
        ok.addEventListener('click', apply);
        clear.addEventListener('click', () => {
            filterTexts[c] = '';
            filterValues[c] = undefined;
            closeMenu();
            target.apply();
            view.focus();
        });
        menu.onkeydown = e => {
            e.stopPropagation();
            if (e.isComposing || e.keyCode === 229) return;
            if (e.key === 'Enter' && e.target.tagName === 'INPUT' && e.target.type !== 'checkbox') { apply(); e.preventDefault(); }
            else if (e.key === 'Escape') { closeMenu(); view.focus(); e.preventDefault(); }
        };

        const buttons = el('div', 'buttons');
        buttons.append(ok, clear);
        // As a spreadsheet has it: the ways to ask about the column's numbers, in a menu of their own.
        const more = el('div', 'more');
        more.append(el('span', null, say('numberFilters')), el('span', 'arrow', '▸'));
        more.tabIndex = 0;
        const openNumbers = () => openSubmenu(c, more);
        more.addEventListener('click', openNumbers);
        more.addEventListener('mouseenter', openNumbers);
        more.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === 'ArrowRight' || e.key === ' ') { openNumbers(); e.preventDefault(); e.stopPropagation(); } });
        for (const other of [condition, pick, list]) other.addEventListener('mouseenter', () => { submenu.hidden = true; });

        // The order of the rows shown, by this column. The file is not changed: it is the view that is put in order.
        const order = (word, descending) => {
            const row = el('div', 'more' + (sorted && sorted.column === c && sorted.descending === descending ? ' chosen' : ''));
            row.append(el('span', null, say(word)));
            row.addEventListener('mouseenter', () => { submenu.hidden = true; });
            row.addEventListener('click', () => target.sort(c, descending));
            return row;
        };
        const sorts = [order('sortAscending', false), order('sortDescending', true)];
        if (sorted) {
            const clear = el('div', 'more');
            clear.append(el('span', null, say('clearSort')));
            clear.addEventListener('click', () => target.sort(null, false));
            sorts.push(clear);
        }
        // Sorted by this column, a table of the book: the order can be made the book's own (DESIGN.md §11.64).
        // (Not the rows under an opened row of a pivot: no line of the book lists them.)
        if (target.book && sorted && sorted.column === c && book && !page && !chart) {
            const write = el('div', 'more');
            write.append(el('span', null, say('sortToBook')));
            write.addEventListener('mouseenter', () => { submenu.hidden = true; });
            write.addEventListener('click', () => { closeMenu(); send('sortToBook', {}); view.focus(); });
            sorts.push(write);
        }

        menu.append(...sorts, el('hr'), condition, more, pick, list, note, buttons);
        menu.hidden = false;
        const box = under.getBoundingClientRect();
        menu.style.left = Math.max(4, Math.min(box.left, document.documentElement.clientWidth - menu.offsetWidth - 8)) + 'px';
        menuUnder = under;
        placeMenu();
        condition.focus();
        condition.select();
        target.ask(menuId, c);
    }

    // The values the column holds, each with a box: ticked when rows with it are shown.
    function listValues(values, complete) {
        const list = menu.querySelector('.list'), note = menu.querySelector('.list + .note');
        const chosen = (menuFor || gridMenu).values[menuColumn];
        const has = chosen && new Set(chosen.map(v => v.toLowerCase()));
        list.replaceChildren();
        const item = (text, count, checked) => {
            const label = el('label');
            const box = document.createElement('input');
            box.type = 'checkbox';
            box.checked = checked;
            label.append(box, el('span', 'text', text));
            if (count !== null) label.append(el('span', 'count', count.toLocaleString()));
            list.append(label);
            return { box, label };
        };
        // The first box ticks or unticks all that are in view.
        const everything = item(say('selectAll'), null, !has);
        everything.label.classList.add('all');
        menuItems = values.map(v => Object.assign({ value: v.value, shown: v.shown ?? v.value, count: v.count }, item(v.value === '' ? say('emptyValue') : v.shown ?? v.value, v.count, !has || has.has(v.value.toLowerCase()))));
        everything.box.addEventListener('change', () => { for (const one of menuItems) if (!one.label.hidden) one.box.checked = everything.box.checked; });
        list.addEventListener('change', () => { everything.box.checked = menuItems.every(one => one.label.hidden || one.box.checked); });
        note.hidden = complete;
        note.textContent = complete ? '' : say('tooMany', values.length.toLocaleString());
        placeMenu();        // (with the values in it, it is taller than it was)
    }

    // The menu is put under the header it was opened from, and kept in the frame: where there is little room under the
    // header (the texts over the grid take much of the frame), the list of values is made shorter first, to be scrolled;
    // what does not fit even then goes up, over the header. (Put under it whatever the room, its buttons were out of sight.)
    // It goes with its header: when the line over the tabs is dragged, the texts are folded, or the window is made another size.
    window.addEventListener('resize', () => placeMenu());
    let menuUnder = null;
    function placeMenu() {
        // (A name over the rows under an opened row is made again when the rows are drawn: the menu stays where it is.)
        if (menu.hidden || !menuUnder || !menuUnder.isConnected) return;
        const list = menu.querySelector('.list'), page = document.documentElement, box = menuUnder.getBoundingClientRect();
        if (list) list.style.maxHeight = '';
        const room = page.clientHeight - box.bottom - 8;
        if (list && menu.offsetHeight > room) list.style.maxHeight = Math.max(room - (menu.offsetHeight - list.offsetHeight), 110) + 'px';
        menu.style.top = Math.max(4, Math.min(box.bottom, page.clientHeight - menu.offsetHeight - 8)) + 'px';
    }

    // ---- the number filters of a column's menu ----

    // Each: the word for its caption, the key that chooses it, and what it does. Null: a line between groups.
    const NUMBER_FILTERS = [
        ['equals', 'E', '='], ['notEquals', 'N', '!='], null,
        ['greater', 'G', '>'], ['greaterOrEqual', 'O', '>='], ['less', 'L', '<'], ['lessOrEqual', 'Q', '<='], ['between', 'W', 'between'], null,
        ['top10', 'T', 'top'], ['aboveAverage', 'A', '>avg'], ['belowAverage', 'O', '<avg'], null,
        ['custom', 'F', 'custom'],
    ];

    const submenu = el0('div', 'submenu');
    submenu.hidden = true;
    document.body.append(submenu);
    const dialog = el0('div', 'dialog');
    dialog.hidden = true;
    document.body.append(dialog);

    // A caption with its key underlined; a caption that does not have the letter gets it after, in brackets.
    function caption(text, key) {
        const node = el('span');
        const at = text.toUpperCase().indexOf(key);
        if (at < 0) {
            const dots = text.endsWith('...') ? '...' : '';
            node.append(text.slice(0, text.length - dots.length) + '(', el('u', null, key), ')' + dots);
        } else {
            node.append(text.slice(0, at), el('u', null, text[at]), text.slice(at + 1));
        }
        return node;
    }

    function openSubmenu(c, beside) {
        submenu.replaceChildren();
        for (const item of NUMBER_FILTERS) {
            if (!item) { submenu.append(el('hr')); continue; }
            const [word, key, what] = item;
            const row = el('div', 'item');
            row.dataset.key = key;
            row.append(caption(say(word), key));
            row.addEventListener('click', () => numberFilter(c, what));
            submenu.append(row);
        }
        submenu.hidden = false;
        const box = beside.getBoundingClientRect(), page = document.documentElement;
        const right = box.right + submenu.offsetWidth + 4 <= page.clientWidth;
        submenu.style.left = (right ? box.right + 2 : Math.max(box.left - submenu.offsetWidth - 2, 4)) + 'px';
        submenu.style.top = Math.max(Math.min(box.top - 4, page.clientHeight - submenu.offsetHeight - 6), 4) + 'px';
    }

    // The letter of an item chooses it while the items are open (the first that has the letter).
    window.addEventListener('keydown', e => {
        if (submenu.hidden || e.ctrlKey || e.metaKey || e.altKey && e.key.length !== 1) return;
        if (e.target.tagName === 'INPUT' && e.target.type !== 'checkbox') return;
        if (e.key === 'Escape' || e.key === 'ArrowLeft') { submenu.hidden = true; e.preventDefault(); e.stopPropagation(); return; }
        const row = [...submenu.querySelectorAll('.item')].find(item => item.dataset.key === e.key.toUpperCase());
        if (row) { row.click(); e.preventDefault(); e.stopPropagation(); }
    }, true);

    // Gives a column a condition in place of what it had, and shows the rows.
    function setCondition(c, text) {
        // (Of the columns the menu was opened for: the grid's, or those under the opened rows of a pivot. See openMenu.)
        const target = menuFor || gridMenu;
        target.texts[c] = text;
        target.values[c] = undefined;
        closeMenu();
        target.apply();
        view.focus();
    }

    function numberFilter(c, what) {
        if (what === '>avg' || what === '<avg') setCondition(c, what);
        else if (what === 'top') askTop(c);
        else if (what === 'between') askCustom(c, '>=', '<=');
        else if (what === 'custom') askCustom(c, '=', null);
        else askCustom(c, what, null);
    }

    // A small window over the grid that asks for what a filter needs. `done` composes the condition, or null to stay.
    function ask(c, title, content, done, first) {
        closeMenu();
        dialog.replaceChildren();
        const ok = el('button', 'ok', say('ok')), cancel = el('button', null, say('cancel'));
        const close = () => { dialog.hidden = true; view.focus(); };
        const accept = () => { const text = done(); if (text !== null) { dialog.hidden = true; setCondition(c, text); } };
        ok.addEventListener('click', accept);
        cancel.addEventListener('click', close);
        dialog.onkeydown = e => {
            e.stopPropagation();
            if (e.isComposing || e.keyCode === 229) return;
            if (e.key === 'Enter') { accept(); e.preventDefault(); }
            else if (e.key === 'Escape') { close(); e.preventDefault(); }
        };
        const buttons = el('div', 'buttons');
        buttons.append(ok, cancel);
        dialog.append(el('div', 'title', title), el('div', 'about', say('showRows', (menuFor || gridMenu).name(c))), content, buttons);
        dialog.hidden = false;
        first.focus();
        if (first.select) first.select();
    }

    function choice(options, chosen) {
        const select = document.createElement('select');
        for (const [value, text] of options) {
            const option = el('option', null, text);
            option.value = value;
            select.append(option);
        }
        select.value = chosen;
        return select;
    }

    // One or two conditions on the column, both to hold or either: "equals…", "between…", and the custom filter.
    function askCustom(c, first, second) {
        const kinds = [['=', say('opEquals')], ['!=', say('opNotEquals')], ['>', say('opGreater')], ['>=', say('opGreaterOrEqual')],
            ['<', say('opLess')], ['<=', say('opLessOrEqual')], ['contains', say('opContains')]];
        const op1 = choice(kinds, first), op2 = choice([['none', '']].concat(kinds), second || 'none');
        const value1 = document.createElement('input'), value2 = document.createElement('input');
        value1.spellcheck = value2.spellcheck = false;
        const and = document.createElement('input'), or = document.createElement('input');
        and.type = or.type = 'radio';
        and.name = or.name = 'both';
        and.checked = true;
        const line = (...nodes) => { const row = el('div', 'line'); row.append(...nodes); return row; };
        const label = (box, text) => { const node = el('label'); node.append(box, text); return node; };
        const content = el('div', 'content');
        content.append(line(op1, value1), line(label(and, say('and')), label(or, say('or'))), line(op2, value2));
        // "contains" is the plain text; the others are their sign before the value.
        const part = (op, value) => (op === 'contains' ? '' : op) + value.trim();
        ask(c, say('customTitle'), content, () => {
            const parts = [part(op1.value, value1.value)];
            if (op2.value !== 'none') parts.push(part(op2.value, value2.value));
            if (parts.some(p => p === '')) return null;             // "contains" nothing: something is still to be typed
            return parts.join(and.checked ? ' & ' : ' | ');
        }, value1);
    }

    // The largest or the smallest numbers of the column: how many, or what part of them.
    function askTop(c) {
        const which = choice([['top', say('top')], ['bottom', say('bottom')]], 'top');
        const count = document.createElement('input');
        count.type = 'number';
        count.min = '1';
        count.value = '10';
        const unit = choice([['', say('items')], ['%', say('percent')]], '');
        const row = el('div', 'line');
        row.append(which, count, unit);
        const content = el('div', 'content');
        content.append(row);
        ask(c, say('topTitle'), content, () => {
            const n = Math.floor(Number(count.value));
            return n >= 1 ? `${which.value} ${n}${unit.value}` : null;
        }, count);
    }

    // ---- how the file is written: its encoding, and the sign between its fields ----

    // What was found from the file is shown in the status line. A press there lets the reader say
    // otherwise, when the text is garbled or the lines are one wide column each.
    const formatMenu = el0('div', 'formatmenu');
    formatMenu.hidden = true;
    document.body.append(formatMenu);

    formatText.addEventListener('click', () => {
        if (!format) return;
        if (!formatMenu.hidden) { formatMenu.hidden = true; return; }
        formatMenu.replaceChildren();
        const item = (text, chosen, act) => {
            const row = el('div', 'item' + (chosen ? ' chosen' : ''), text);
            row.addEventListener('click', () => { formatMenu.hidden = true; act(); });
            formatMenu.append(row);
        };
        // The one not being chosen stays as it is: as said, or as found.
        const read = (encoding, delimiter) => vscode.postMessage({ type: 'readAs', encoding: encoding ?? null, delimiter: delimiter ?? null });
        const saidEncoding = format.saidEncoding ? format.encodingKey : null, saidDelimiter = format.saidDelimiter ? format.delimiter : null;

        formatMenu.append(el('div', 'group', say('encoding')));
        item(say('auto'), !format.saidEncoding, () => read(null, saidDelimiter));
        for (const name of format.encodings) item(name.toUpperCase(), format.saidEncoding && name === format.encodingKey, () => read(name, saidDelimiter));
        formatMenu.append(el('hr'), el('div', 'group', say('separator')));
        item(say('auto'), !format.saidDelimiter, () => read(saidEncoding, null));
        for (const [sign, word] of Object.entries(SIGNS)) item(say(word), format.saidDelimiter && sign === format.delimiter, () => read(saidEncoding, sign));

        formatMenu.hidden = false;
        const box = formatText.getBoundingClientRect();
        formatMenu.style.left = Math.max(4, Math.min(box.left, document.documentElement.clientWidth - formatMenu.offsetWidth - 8)) + 'px';
        formatMenu.style.top = Math.max(box.top - formatMenu.offsetHeight - 4, 4) + 'px';
    });

    // ---- the menu of the right mouse button: the clipboard, and the shape of the table ----

    const context = el0('div', 'context');
    context.hidden = true;
    document.body.append(context);

    // Asks for one line of text in the small window (a column's name).
    function askText(title, about, value, accept) {
        closeMenu();
        dialog.replaceChildren();
        const box = document.createElement('input');
        box.spellcheck = false;
        box.value = value;
        const ok = el('button', 'ok', say('ok')), cancel = el('button', null, say('cancel'));
        const close = () => { dialog.hidden = true; view.focus(); };
        const done = () => { close(); accept(box.value); };
        ok.addEventListener('click', done);
        cancel.addEventListener('click', close);
        dialog.onkeydown = e => {
            e.stopPropagation();
            if (e.isComposing || e.keyCode === 229) return;
            if (e.key === 'Enter') { done(); e.preventDefault(); }
            else if (e.key === 'Escape') { close(); e.preventDefault(); }
        };
        const line = el('div', 'line'), buttons = el('div', 'buttons'), content = el('div', 'content');
        line.append(box);
        content.append(line);
        buttons.append(ok, cancel);
        dialog.append(el('div', 'title', title), el('div', 'about', about), content, buttons);
        dialog.hidden = false;
        box.focus();
        box.select();
    }

    const shape = (what, more) => vscode.postMessage(Object.assign({ type: 'shape', what }, more));

    // The menu, where the mouse was pressed: each item a name and what it does; null: a line between.
    function showContext(items, e) {
        context.replaceChildren();
        for (const item of items) {
            if (!item) { context.append(el('hr')); continue; }
            const row = el('div', 'item', item[0]);
            row.addEventListener('click', () => { context.hidden = true; item[1](); view.focus(); });
            context.append(row);
        }
        context.hidden = false;
        const page = document.documentElement;
        context.style.left = Math.max(4, Math.min(e.clientX, page.clientWidth - context.offsetWidth - 6)) + 'px';
        context.style.top = Math.max(4, Math.min(e.clientY, page.clientHeight - context.offsetHeight - 6)) + 'px';
    }

    // Over a table of a book: its column renamed, given a type or hidden (written into the book, and for a name
    // into the file), its rows deleted. What a pivot or a view shows is calculated: a column of it is hidden, no more.
    // The name a row is bookmarked with, asked for; `done` is given it (nothing when none is typed).
    // A row named already (`mark NAME = ROW`): its name given anew, the one it has in the box (DESIGN.md §3.48).
    function askMarkName(done, now = '') {
        askText(say(now ? 'markRenamed' : 'markNamed').replace(/\.\.\.$|…$/, ''), say('markNamedAbout'), now, name => { if (name.trim() && name.trim() !== now) done(name.trim()); });
    }
    // The item of a row's menu that names it, or renames it when it has a name.
    function nameItem(why, done) {
        const now = why && why.names && why.names[0] || '';
        return [say(now ? 'markRenamed' : 'markNamed'), () => askMarkName(done, now)];
    }

    function bookMenu(e) {
        const shown = shownTable();
        if (!shown || shown.view) return;
        // A row of the source under an opened row of a pivot: marked or unmarked in the table it is a row of, as from
        // that table's own tab; a row a condition marks says the conditions, each going to its line.
        const under = e.target.closest ? e.target.closest('.row.detail') : null;
        if (under) {
            e.preventDefault();
            const at = place(+under.dataset.r), source = sourceOf(at), d = opened.get(at.g);
            if (!source || !d) return;
            focusDetail(at);
            const mark = name => vscode.postMessage(Object.assign({ type: 'mark', table: d.source, row: source.row, whole: true }, name === undefined ? {} : { name }));
            const why = source.mark ? source.markBy : null;
            const items = [];
            items.push([say(why && why.named ? 'unmarkRow' : 'markRow'), () => mark()], nameItem(why, mark));
            for (const condition of (why && why.by) || []) items.push([say('markedBy', condition.text), () => reveal(condition.line)]);
            showContext(items, e);
            return;
        }
        const name = e.target.closest ? e.target.closest('#head .cell') : null;
        if (name && name.classList.contains('add')) return;
        const at = name ? null : cellOf(e.target);
        if (!name && !at) return;
        e.preventDefault();
        const items = [];
        if (name) {
            const c = +name.dataset.c;
            select(0, c, rows - 1, c);
            if (shown.typed && kinds[c] !== 'key') items.push([say('renameColumn'), () => askText(say('renameColumn'), say('columnName'), header[c] || '', text => send('column', { what: 'rename', column: c, text }))]);
            if (shown.typed && kinds[c] === 'data') items.push([say('columnType'), () => askText(say('columnType'), say('columnTypeAbout'), types[c] || '', text => send('column', { what: 'type', column: c, text }))]);
            // Its place among the columns shown (the book's `show` line says the order; the file is as it was).
            if (!shown.pivot && c > 0) items.push([say('moveLeft'), () => send('column', { what: 'left', column: c })]);
            if (!shown.pivot && c < columns - 1) items.push([say('moveRight'), () => send('column', { what: 'right', column: c })]);
            if (items.length > 0) items.push(null);
            items.push([say('hideColumn'), () => send('column', { what: 'hide', column: c })]);
            for (const hidden of (shown.hidden || []).slice(0, 12)) items.push([say('showColumn', hidden), () => send('column', { what: 'show', column: -1, text: hidden })]);
            // Deleted: out of every line of its file (a calculated one: its line of the book). Not while the book uses it.
            if (shown.typed && kinds[c] !== 'key') items.push(null, [say('deleteColumn'), () => send('column', { what: 'delete', column: c })]);
        } else {
            if (shown.pivot || vis || isNewRow(at.r)) return;
            const b = selection && bounds(selection);
            if (!(b && at.r >= b.r0 && at.r <= b.r1)) { if (at.c < 0) select(at.r, 0, at.r, columns - 1); else select(at.r, at.c, at.r, at.c); }
            // The row pressed: bookmarked, or its bookmark taken away (written into the book: `mark at …`). A row a condition
            // marks (`mark 状態 = 429`) is not unmarked from here, only in the book: the conditions that mark it are said
            // instead, and each goes to its line. (Once, its bookmark was offered to be taken away, and nothing happened.)
            const pressed = cache.get(at.r);
            const why = pressed && pressed.mark ? pressed.markBy : null;
            items.push([say(why && why.named ? 'unmarkRow' : 'markRow'), () => send('mark', { row: at.r })]);
            // With a name (`mark NAME = TABLE["FILE:LINE"]` at the margin): a text quotes the row by it. DESIGN.md §11.115.
            items.push(nameItem(why, name => send('mark', { row: at.r, name })));
            for (const condition of (why && why.by) || []) items.push([say('markedBy', condition.text), () => reveal(condition.line)]);
            const now = bounds(selection), last = Math.min(now.r1, tableRows - 1);
            if (shown.typed && last >= now.r0) items.push(null, [say('deleteRows', (last - now.r0 + 1).toLocaleString()), () => send('deleteRows', { firstRow: now.r0, lastRow: last })]);
        }
        showContext(items, e);
    }

    view.addEventListener('contextmenu', e => {
        if (!editable || (book && e.target.closest && e.target.closest('.row.detail'))) { if (book) bookMenu(e); return; }
        e.preventDefault();
        const name = e.target.closest ? e.target.closest('#head .cell') : null;
        const at = name ? null : cellOf(e.target);
        if (!name && !at) return;

        // A press outside what is selected selects what is pressed: the menu is about that.
        if (name) {
            const c = +name.dataset.c, b = selection && bounds(selection);
            if (!(b && b.r0 === 0 && b.r1 === rows - 1 && c >= b.c0 && c <= b.c1)) select(0, c, rows - 1, c);
        } else {
            const b = selection && bounds(selection), c = at.c < 0 ? 0 : at.c;
            const inside = b && at.r >= b.r0 && at.r <= b.r1 && (at.c < 0 ? b.c0 === 0 && b.c1 === columns - 1 : c >= b.c0 && c <= b.c1);
            if (!inside) { if (at.c < 0) select(at.r, 0, at.r, columns - 1); else select(at.r, at.c, at.r, at.c); }
        }
        const b = selection ? bounds(selection) : { r0: 0, c0: 0, r1: -1, c1: 0 };
        const rowCount = b.r1 - b.r0 + 1, columnCount = b.c1 - b.c0 + 1;
        const column = name ? +name.dataset.c : b.c0;

        const items = [];
        if (!name && rows > 0) {
            // The row pressed: bookmarked, or its bookmark taken away (a line of the book that reads the file: `mark at …`).
            const pressed = at ? cache.get(at.r) : null;
            if (pressed && pressed.line) items.push([say(pressed.mark && pressed.named ? 'unmarkRow' : 'markRow'), () => send('mark', { row: at.r, line: pressed.line })], null);
            items.push([say('cut'), () => send('copy', { block: block(), cut: true })],
                [say('copy'), () => send('copy', { block: block(), cut: false })],
                [say('paste'), () => send('paste', { row: b.r0, column: b.c0, rows: rowCount, columns: columnCount })], null,
                [say('insertRowAbove'), () => shape('insertRows', { row: b.r0, count: rowCount })],
                [say('insertRowBelow'), () => shape('insertRows', { row: b.r1 + 1, count: rowCount })],
                [say('deleteRows', rowCount.toLocaleString()), () => shape('deleteRows', { firstRow: b.r0, lastRow: b.r1 })]);
        } else if (!name) {
            items.push([say('insertRowBelow'), () => shape('insertRows', { row: 0, count: 1 })]);
        }
        // What is done to columns is in the menu of their names only, as in the preview of a book (DESIGN.md §11.62).
        if (name) {
            const named = (what, at) => askText(say(what), say('columnName'), '', text => shape('insertColumn', { column: at, name: text }));
            items.push([say('insertColumnLeft'), () => named('insertColumnLeft', b.c0)],
                [say('insertColumnRight'), () => named('insertColumnRight', b.c1 + 1)],
                [say('deleteColumns', columnCount.toLocaleString()), () => shape('deleteColumns', { firstColumn: b.c0, lastColumn: b.c1 })],
                [say('renameColumn'), () => askText(say('renameColumn'), say('columnName'), header[column] || '', text => shape('renameColumn', { column, name: text }))]);
            // Where the wish to sum up comes: from the column itself, a book with a pivot by it (a column of numbers: it
            // added up), made beside the file (DESIGN.md §11.75).
            if (!book && header[column]) items.push(null, [say(numbers[column] ? 'pivotSumColumn' : 'pivotByColumn', header[column]), () => vscode.postMessage({ type: 'pivotBy', column: header[column] })]);
        }

        showContext(items, e);
    });

    window.addEventListener('keydown', e => { if (!context.hidden && e.key === 'Escape') { context.hidden = true; e.preventDefault(); e.stopPropagation(); } }, true);

    // A press outside the menu closes it.
    window.addEventListener('mousedown', e => {
        if (!filesMenu.hidden && !filesMenu.contains(e.target) && !(e.target.closest && e.target.closest('.open-data'))) filesMenu.hidden = true;
        if (!context.hidden && !context.contains(e.target)) context.hidden = true;
        if (!formatMenu.hidden && !formatMenu.contains(e.target) && e.target !== formatText) formatMenu.hidden = true;
        if (!menu.hidden && !menu.contains(e.target) && !submenu.contains(e.target) && !(e.target.classList && e.target.classList.contains('drop'))) closeMenu(); }, true);

    // ---- the files of the book, to open one ----

    // The list under the button of the files a book reads (DESIGN.md §11.80): by the table that reads them, the table in
    // front first; with more than a few, a box over it to find one by its name. One chosen is opened, under the preview.
    const filesMenu = el0('div', 'files');
    filesMenu.hidden = true;
    filesMenu.tabIndex = -1;
    document.body.append(filesMenu);
    let filesUnder = null;
    function showFiles(groups) {
        const all = groups.flatMap(g => g.files);
        const open = f => { filesMenu.hidden = true; vscode.postMessage({ type: 'openData', file: f.uri }); };
        if (all.length === 1) { open(all[0]); return; }
        if (all.length === 0 || !filesUnder) return;
        const ordered = [...groups].sort((a, b) => (b.table === table) - (a.table === table));
        filesMenu.replaceChildren();
        const find = all.length > 10 ? el('input', 'find') : null;
        if (find) { find.placeholder = say('filesFilter'); filesMenu.append(find); }
        const list = el('div', 'list'), none = el('div', 'none', say('filesNone'));
        none.hidden = true;
        const items = [];
        for (const g of ordered) {
            const head = el('div', 'group', g.table);
            list.append(head);
            for (const f of g.files) {
                const item = el('div', 'item', f.name);
                item.title = f.name;
                item.addEventListener('click', () => open(f));
                item.addEventListener('mousemove', () => mark(items.findIndex(one => one.item === item)));
                list.append(item);
                items.push({ item, head, name: f.name.toLowerCase(), f });
            }
        }
        filesMenu.append(list, none);
        let at = -1;
        const shown = () => items.filter(one => !one.item.hidden);
        function mark(i) {
            at = i;
            items.forEach((one, k) => one.item.classList.toggle('on', k === i));
            if (i >= 0) items[i].item.scrollIntoView({ block: 'nearest' });
        }
        const narrow = () => {
            const q = find ? find.value.trim().toLowerCase() : '';
            for (const one of items) one.item.hidden = q !== '' && !one.name.includes(q);
            list.querySelectorAll('.group').forEach(head => { head.hidden = !items.some(one => one.head === head && !one.item.hidden); });
            none.hidden = shown().length > 0;
            const first = shown()[0];
            mark(first ? items.indexOf(first) : -1);
        };
        if (find) find.addEventListener('input', narrow);
        filesMenu.onkeydown = e => {
            const seen = shown(), now = seen.indexOf(items[at]);
            if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
                const next = seen[Math.max(0, Math.min(seen.length - 1, now + (e.key === 'ArrowDown' ? 1 : -1)))];
                if (next) mark(items.indexOf(next));
                e.preventDefault();
            } else if (e.key === 'Enter') { if (at >= 0 && !items[at].item.hidden) open(items[at].f); e.preventDefault(); }
            else if (e.key === 'Escape') { filesMenu.hidden = true; filesUnder.focus(); e.preventDefault(); }
            e.stopPropagation();
        };
        filesMenu.hidden = false;
        // Under the button, its right edge at the button's (the button stands at the right of the line).
        const box = filesUnder.getBoundingClientRect();
        filesMenu.style.top = box.bottom + 2 + 'px';
        filesMenu.style.left = Math.max(4, Math.min(box.right - filesMenu.offsetWidth, document.documentElement.clientWidth - filesMenu.offsetWidth - 4)) + 'px';
        narrow();
        (find || filesMenu).focus();
    }

    // ---- looking for a text ----

    const findBox = document.createElement('input');
    findBox.spellcheck = false;
    const findPattern = el('button', null, '.*');     // on: what is typed is a regular expression
    const findBack = el('button', null, '↑'), findOn = el('button', null, '↓'), findClose = el('button', null, '✕');
    // A second line, shown when asked for (Ctrl+H, or the mark at the left): the text to put in its place.
    const findMore = el('button', null, '▸');
    const replaceBox = document.createElement('input');
    replaceBox.spellcheck = false;
    const replaceOne = el('button'), replaceEvery = el('button');
    const findLine = el('div', 'line'), replaceLine = el('div', 'line second');
    findLine.append(findMore, findBox, findPattern, findBack, findOn, findClose);
    replaceLine.append(replaceBox, replaceOne, replaceEvery);
    replaceLine.hidden = true;
    findBar.append(findLine, replaceLine);
    findMore.addEventListener('click', () => { showFind(replaceLine.hidden); });

    // In the active cell, then on to the next that holds the text; or in every cell shown.
    function replace(all) {
        if (!findBox.value) return;
        send('replace', { text: findBox.value, with: replaceBox.value, row: selection ? selection.r1 : 0, column: selection ? selection.c1 : -1,
            regex: findPattern.classList.contains('on'), all });
    }
    replaceOne.addEventListener('click', () => replace(false));
    replaceEvery.addEventListener('click', () => replace(true));
    replaceBox.addEventListener('keydown', e => {
        e.stopPropagation();
        if (e.isComposing || e.keyCode === 229) return;
        if (e.key === 'Enter') { replace(e.ctrlKey && e.altKey); e.preventDefault(); }
        else if (e.key === 'Escape') { hideFind(); e.preventDefault(); }
    });
    const togglePattern = () => { findPattern.classList.toggle('on'); findBox.focus(); };
    findPattern.addEventListener('click', togglePattern);
    findBox.addEventListener('keydown', e => { if (e.altKey && e.key.toLowerCase() === 'r') { togglePattern(); e.preventDefault(); } });

    // `replace`: with the line to put another text in its place (true), without it (false), or as it was (left out).
    function showFind(replace) {
        if (!editable) return;
        if (replace !== undefined) replaceLine.hidden = !replace;
        findMore.textContent = replaceLine.hidden ? '▸' : '▾';
        findMore.title = say('showReplace');
        replaceBox.placeholder = say('replaceWith');
        replaceOne.textContent = say('replaceOne');
        replaceEvery.textContent = say('replaceAll');
        findBox.placeholder = say('find');
        findPattern.title = say('regex');
        findBar.hidden = false;
        findBox.focus();
        findBox.select();
    }

    // From the active cell to the next cell that holds the text (or the one before).
    function find(backward) {
        if (!findBox.value) return;
        send('find', { text: findBox.value, row: selection ? selection.r1 : 0, column: selection ? selection.c1 : -1, backward, regex: findPattern.classList.contains('on') });
    }

    function hideFind() {
        findBar.hidden = true;
        view.focus();
    }

    findBox.addEventListener('keydown', e => {
        e.stopPropagation();
        if (e.isComposing || e.keyCode === 229) return;
        if (e.key === 'Enter') { find(e.shiftKey); e.preventDefault(); }
        else if (e.key === 'Escape') { hideFind(); e.preventDefault(); }
    });
    findBack.addEventListener('click', () => find(true));
    findOn.addEventListener('click', () => find(false));
    findClose.addEventListener('click', hideFind);

    // In the status line: the two, for the mouse and to say which keys they are on.
    const tools = el('span', 'tools');
    const findLink = el('a'), filterLink = el('a');
    findLink.title = 'Ctrl+F';
    filterLink.title = 'Ctrl+Shift+L';
    findLink.addEventListener('click', showFind);
    filterLink.addEventListener('click', showFilters);
    // The rows a table of a book marks: shown alone, or each with so many rows before and after it.
    const marksBox = el('span', 'marks'), marksLink = el('a', null, '★'), aroundBox = document.createElement('input');
    aroundBox.type = 'number'; aroundBox.min = '0'; aroundBox.max = '1000'; aroundBox.value = '0';
    // ▲ ▼: the marked row before and after the selected one, and which of how many it is (as Alt+Up and Alt+Down).
    const lastMarkButton = el('a', 'step', '▲'), nextMarkButton = el('a', 'step', '▼'), markCount = el('span', 'count', '');
    let markCountOf = null;

    // Beside the scroll bar, a line for each marked row, where it is among the rows (as the editor marks what is found
    // beside its own): where the marks are, at a look, in a table of a million rows; a line pressed goes to its row. Of
    // very many, the server gives the first of each stretch: no more can be drawn in a bar a few hundred pixels tall.
    const markRuler = el('div', 'mark-ruler');
    markRuler.hidden = true;
    document.getElementById('stage').append(markRuler);
    let markRulerAsked = 0, markRulerShown = null;
    function askMarkRuler(of) {
        const asked = ++markRulerAsked;
        if (of === null) { markRulerShown = null; markRuler.hidden = true; markRuler.replaceChildren(); return; }
        vscode.postMessage({ type: 'markedRows', table: of, asked });
    }
    function drawMarkRuler() {
        const m = markRulerShown;
        markRuler.replaceChildren();
        markRuler.hidden = !m || m.rows.length === 0 || rows <= 0;
        if (markRuler.hidden) return;
        // Over the rows only: from under the names to over the bar that scrolls sideways (and the totals), the zoom with them.
        const top = (head.offsetHeight + filterBar.offsetHeight) * zoom, bar = view.offsetHeight - view.clientHeight;
        const height = Math.max(view.getBoundingClientRect().height - top - bar - (foot.hidden ? 0 : ROW * zoom), 1);
        markRuler.style.top = top + 'px';
        markRuler.style.height = height + 'px';
        markRuler.style.right = (view.offsetWidth - view.clientWidth) * zoom + 'px';
        markRuler.title = say('markRulerWhy', m.count.toLocaleString());
        // (The rows bookmarked by their line over the others, in their own color: the ones the reader put there.)
        const named = new Set(m.named);
        for (const row of [...m.rows.filter(r => !named.has(r)), ...m.named]) {
            const at = shownOf(row);
            const tick = el('div', named.has(row) ? 'tick named' : 'tick');
            // (A named one says its name when pointed at: the line of the ruler says the rest.)
            const names = m.names[m.named.indexOf(row)];
            if (names && names.length > 0) tick.title = '★ ' + names.join(', ');
            tick.style.top = Math.min(at / Math.max(rows, 1) * height, height - 2) + 'px';
            tick.addEventListener('mousedown', e => {
                e.preventDefault();
                e.stopPropagation();
                const c = selection ? selection.c1 : 0, r = seenAt(row);
                select(r, c, r, c);
                bringIntoView(r, c, MARK_MARGIN);
                draw();
            });
            markRuler.append(tick);
        }
    }
    window.addEventListener('resize', drawMarkRuler);
    const stepMark = back => send('nextMark', { row: selection ? selection.r1 : -1, back });
    lastMarkButton.addEventListener('click', () => stepMark(true));
    nextMarkButton.addEventListener('click', () => stepMark(false));
    marksBox.append(marksLink, lastMarkButton, nextMarkButton, markCount, el('span', 'pm', '±'), aroundBox);
    marksBox.hidden = true;
    const aroundNow = () => Math.max(0, Math.min(1000, Math.floor(+aroundBox.value || 0)));
    const marksOn = () => { const t = shownTable(); return !!t && !!t.filter && t.filter.around !== null && t.filter.around !== undefined; };
    // Only the marked rows, all the rows again, or more or fewer about them: of a table of a million rows it takes some
    // seconds (the rows are gone through, and the preview made again). A bar runs over the grid meanwhile, until the
    // answer comes, so that the press is seen to have been taken. (The bar can say no more: how far it has got is not known.)
    const marksBusy = el('div', 'busy-bar');
    marksBusy.hidden = true;
    document.getElementById('stage').append(marksBusy);
    let marksAsked = 0;
    function askMarked(around) {
        marksAsked++;
        marksBusy.hidden = false;
        marksBox.classList.add('busy');
        send('marked', withRow({ around }));
    }
    marksLink.addEventListener('click', () => askMarked(marksOn() ? null : aroundNow()));
    aroundBox.addEventListener('change', () => { if (marksOn()) askMarked(aroundNow()); });
    aroundBox.addEventListener('keydown', e => e.stopPropagation());
    tools.append(marksBox, findLink, filterLink);
    tools.hidden = true;
    document.getElementById('status').append(tools);

    // Wherever the keys are (the grid, a box): Ctrl+F looks for a text, Ctrl+Shift+L shows the filter boxes.
    window.addEventListener('keydown', e => {
        if (!filterable || !(e.ctrlKey || e.metaKey) || e.altKey) return;
        const key = e.key.toLowerCase();
        if (key === 'l' && e.shiftKey) { showFilters(); e.preventDefault(); e.stopPropagation(); }
        if (!editable) return;
        if (key === 'f' && !e.shiftKey) { showFind(); e.preventDefault(); e.stopPropagation(); }
        else if (key === 'h' && !e.shiftKey) { showFind(true); e.preventDefault(); e.stopPropagation(); }
    }, true);

    // ---- typing into a cell ----

    // Opens a box over a cell to type its value in: with what the cell holds, or with `start` in its place.
    let lastTyped = null;             // the cell typed last, with what it held: put back when the value is not taken

    function type(r, c, start) {
        const data = isNewRow(r) ? { cells: [] } : cache.get(r);
        if (!data || typing) return;
        select(r, c, r, c);
        bringIntoView(r, c);
        const box = document.createElement('textarea');
        box.className = 'typing' + (numbers[c] ? ' num' : '');
        box.rows = 1;
        box.spellcheck = false;
        box.value = start ?? data.cells[c] ?? '';
        // (	yped: something was typed into a box opened by a key. A key that types nothing opens the box too: the key
        // that turns an input method on, a dead key. A box left then, by a click elsewhere, holds nothing, and that is
        // not the reader saying the cell is to hold nothing: the cell was emptied so, without a word typed.)
        typing = { r, c, box, before: data.cells[c] ?? '', typed: start === undefined || start !== '' };
        box.addEventListener('input', () => { if (typing && typing.box === box) typing.typed = true; });
        placeBox();
        box.focus();
        if (start === undefined) box.select();

        box.addEventListener('keydown', e => {
            e.stopPropagation();        // the keys are the box's: arrows move in the text, not in the grid
            // (Scrolled away from, and typed on into: the cell is brought back, and the box with it.)
            if (!['Control', 'Shift', 'Alt', 'Meta'].includes(e.key)) { bringIntoView(r, c); placeBox(); }
            if (e.isComposing || e.keyCode === 229) return;         // an input method is at work: Enter chooses a word
            if (e.key === 'Escape') { finish(false); e.preventDefault(); }
            else if (e.key === 'Enter' && e.altKey) { box.setRangeText('\n', box.selectionStart, box.selectionEnd, 'end'); e.preventDefault(); }
            else if (e.key === 'Enter') { finish(true, e.shiftKey ? -1 : 1, 0); e.preventDefault(); }
            else if (e.key === 'Tab') { finish(true, 0, e.shiftKey ? -1 : 1); e.preventDefault(); }
        });
        // A click elsewhere: what was typed stays.
        box.addEventListener('blur', () => { if (typing && typing.box === box) finish(true, 0, 0, false); });
        box.addEventListener('mousedown', e => e.stopPropagation());
    }

    // Puts the box where its cell is (the rows are placed anew with every scroll).
    function placeBox() {
        const { r, c, box } = typing;
        // (Scrolled away from, it waits just out of sight: millions of pixels off, it would be so much more to scroll.)
        box.style.top = Math.max(-ROW, Math.min(topOf(r), view.clientHeight)) + 'px';
        box.style.left = gutter + widths.slice(0, c).reduce((a, b) => a + b, 0) + 'px';
        box.style.minWidth = widths[c] + 'px';
        // (In the pane, beside the rows. Among them, it was taken out each time they were drawn, which ended the typing: at
        // the first scroll. DESIGN.md §11.389.)
        if (box.parentNode !== pane) pane.append(box);
    }

    // Tab as in a spreadsheet's table: to the cell on the right, from the last cell of a row to the first of the next
    // (from the last row to the row under it, when there is one to type a new row into), Shift+Tab back the same way.
    // The cell it goes to, which remembers the column the Tabs started from, for Enter.
    function tab(r, c, back) {
        const [nr, nc] = back ? (c > 0 ? [r, c - 1] : r > 0 ? [r - 1, columns - 1] : [r, c])
            : (c < columns - 1 ? [r, c + 1] : r < rows - 1 ? [r + 1, 0] : [r, c]);
        const from = nr !== r ? nc : tabbed && tabbed.r === r && tabbed.c === c ? tabbed.from : c;
        tabbed = { r: nr, c: nc, from };
        return [nr, nc];
    }

    // The column Enter goes down in: the one the Tabs that reached this cell started from, else its own.
    function entered(r, c) {
        const from = tabbed && tabbed.r === r && tabbed.c === c ? tabbed.from : c;
        tabbed = null;
        return from;
    }

    // The rows the table has, as the file or the book says. When it has the row typed under its last, what was typed
    // into that row meanwhile is written now; until then the row is one of the table here all the same.
    function counted(count) {
        told = count;
        if (adding && count > adding.row) {
            const { row, waiting } = adding;
            adding = null;
            for (const w of waiting) send('set', { row, column: w.column, value: w.value });
        }
        tableRows = adding ? Math.max(count, adding.row + 1) : count;
    }

    // Ends the typing: the value goes to the file (or not), and the active cell moves on as in a spreadsheet.
    // (`back`: the cell is brought into view. Not after a press elsewhere: the grid may have been scrolled since, and what was
    // pressed would go out of sight.)
    function finish(keep, down = 0, right = 0, back = true) {
        const { r, c, box, before, typed } = typing;
        typing = null;
        const value = box.value;
        box.remove();
        if (keep && typed && value !== before) {
            lastTyped = { r, c, value, before };
            const isNew = isNewRow(r);
            if (isNew) {
                adding = { row: r, waiting: [] };
                cache.set(r, { cells: new Array(columns).fill('') });
            }
            const data = cache.get(r);
            if (data) { while (data.cells.length <= c) data.cells.push(''); data.cells[c] = value; }     // shown at once; the file's answer follows
            // (A row of a file is said by its place there too: the book calculated again since may show another row here.)
            if (adding && adding.row === r && !isNew) adding.waiting.push({ column: c, value });
            else send('set', { row: r, column: c, value, at: data && data.at || undefined });
            if (isNew) { counted(told); rebuild(); resize(); }
        }
        // Tab: to the right, on along the rows; Enter: down (after Tabs, below where they started).
        const [nr, nc] = right ? tab(r, c, right < 0) : [r + down, down ? entered(r, c) : c];
        const next = clamp({ r0: 0, c0: 0, r1: nr, c1: nc });
        selection = { r0: next.r1, c0: next.c1, r1: next.r1, c1: next.c1 };
        if (back) bringIntoView(next.r1, next.c1);
        draw();
        view.focus();
    }

    // ---- the status line ----

    // A cell's number: 1200, 1,200, and in a book 1,200 円. Not a percentage, which does not add up.
    function numberOf(text) {
        const m = /^(-?[\d,]+(?:\.\d+)?)(?:\s.*)?$/.exec(text.trim());
        if (!m) return null;
        const n = Number(m[1].replace(/,/g, ''));
        return isFinite(n) ? n : null;
    }

    // The size of the selection and, as a spreadsheet shows them, the sum, the average and the count
    // of the numbers in it: for the part of it that is in the page, when the block is not huge.
    function describe() {
        if (!selection) { selectionText.textContent = ''; return; }
        const b = bounds(selection);
        const height = b.r1 - b.r0 + 1, width = b.c1 - b.c0 + 1;
        const parts = [];
        if (height * width > 1) parts.push(say('selected', height.toLocaleString(), width.toLocaleString()));
        if (height * width > 1 && height * width <= 50_000) {
            let sum = 0, count = 0, complete = true;
            for (let r = b.r0; r <= b.r1 && complete; r++) {
                const data = cache.get(r);
                if (!data) { complete = false; break; }
                for (let c = b.c0; c <= b.c1; c++) {
                    const n = numberOf(data.cells[c] ?? '');
                    if (n !== null) { sum += n; count++; }
                }
            }
            if (complete && count > 1) {
                const show = n => n.toLocaleString(undefined, { maximumFractionDigits: 4 });
                parts.push(say('sum', show(sum)), say('average', show(sum / count)), say('count', count.toLocaleString()));
            }
        }
        selectionText.replaceChildren(...parts.map(part => el('span', null, part)));
    }

    function showMessage(text, bad) {
        messageText.textContent = text || '';
        messageText.title = text || '';
        messageText.className = bad ? 'bad' : '';
        clearTimeout(messageTimer);
        if (text) messageTimer = setTimeout(() => { messageText.textContent = ''; }, bad ? 15000 : 8000);
    }

    // ---- the tip ----

    function showTip(text) {
        const [r, c] = (tip.dataset.anchor || '').split(',');
        const anchor = body.querySelector(`.cell[data-r="${r}"][data-c="${c}"]`);
        if (!anchor || !anchor.matches(':hover')) return;
        tip.textContent = text;
        tip.hidden = false;
        const box = anchor.getBoundingClientRect();
        tip.style.left = Math.max(8, Math.min(box.left, document.documentElement.clientWidth - tip.offsetWidth - 8)) + 'px';
        const below = box.bottom + 4;
        tip.style.top = (below + tip.offsetHeight > document.documentElement.clientHeight ? Math.max(box.top - tip.offsetHeight - 4, 4) : below) + 'px';
    }

    // The whole value of a cell under an opened row, by the cell: shown at once when it rests there a moment, if it is
    // cut off or has more lines than the one shown (its text keeps them: ⏎ is only how the cell writes them).
    function cutTip(part) {
        if (document.body.classList.contains('resizing')) return;
        const anchor = 'part:' + part.parentNode.parentNode.dataset.r + ':' + [...part.parentNode.children].indexOf(part);
        if (tip.dataset.anchor === anchor) return;
        hideTip();
        const row = part.parentNode.parentNode, d = opened.get(+row.dataset.g);
        const at = place(+row.dataset.r), c = [...part.parentNode.children].indexOf(part);
        const text = d && at.d >= 1 && d.rows[at.d - 1] ? String(d.rows[at.d - 1].cells[c] ?? '') : part.textContent.replace(/⏎/g, '\n');
        if (part.scrollWidth <= part.clientWidth && !text.includes('\n')) return;
        tip.dataset.anchor = anchor;
        tipTimer = setTimeout(() => {
            if (!part.isConnected || !part.matches(':hover')) return;
            tip.textContent = text;
            tip.hidden = false;
            const box = part.getBoundingClientRect();
            tip.style.left = Math.max(8, Math.min(box.left, document.documentElement.clientWidth - tip.offsetWidth - 8)) + 'px';
            const below = box.bottom + 4;
            tip.style.top = (below + tip.offsetHeight > document.documentElement.clientHeight ? Math.max(box.top - tip.offsetHeight - 4, 4) : below) + 'px';
        }, 450);
    }

    function hideTip() {
        clearTimeout(tipTimer);
        tipId++;
        tip.dataset.anchor = '';
        tip.hidden = true;
    }

    vscode.postMessage({ type: 'ready' });
})();
