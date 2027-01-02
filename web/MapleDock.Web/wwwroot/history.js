// 기록 탭의 화면. 서버가 전체와 프리셋마다의 모든 날을 그려 두고, 여기서는 고른 것을 필요한 만큼만 보인다. 가장 최근 날이 빠졌으면 그 하루를 받는다. 받기는 records.js 가 맡는다.
import { render } from "./fragments.js";
import { limitText, messageOf } from "./nexon.js";
import { currentFill, fill, noticeOf, readBetween } from "./records.js";
export { forget, readHistory as read } from "./records.js";

/** 줄을 한꺼번에 다 보이면 몇 년치 기록에서 느리다. 데스크톱의 HistoryModel.PageSize 와 같다. */
const PAGE = 60;

/** 처음 고른 기간. 조각에 적은 HistoryRange.All 이다. */
const ALL = "0";

/** 화면을 붙이기 전에 부른다. 고른 것과 보이던 줄 수, 펼친 스탯, 초점은 앞의 화면(previous)에서 옮긴다. source 는 빠진 하루를 받는 데 쓰는 것 { ocid, basic, …records.js 의 fill 에 넘길 handlers } 이다. */
export function watchHistory(content, previous, source) {
    const changedOnly = content.querySelector(".check input");
    // 기록이 없으면 안내뿐이다.
    if (!changedOnly) return;
    const views = [...content.querySelectorAll("[data-view], [data-view-of]")].map(part => ({ part, preset: part.dataset.view ?? part.dataset.viewOf, within: part.dataset.within ?? ALL, isList: part.matches(".days") }));
    const buttons = [...content.querySelectorAll("[data-preset]")], ranges = [...content.querySelectorAll("[data-range]")];
    const more = content.querySelector(".more-days");
    const receiving = content.querySelector("[data-part=receive]");
    if (receiving) watchLacking(receiving, content.querySelector("[data-part=lacking]"), source);
    const kept = previous && pressedIn(previous);
    let preset = buttons.some(button => button.dataset.preset === kept) ? kept : "";
    let range = (previous && pressedIn(previous, "range")) ?? ALL;
    let shown = Number(previous?.dataset.shown ?? PAGE);
    for (const { dataset: { day } } of previous?.querySelectorAll(".days > li:has([open]) [data-day]") ?? []) {
        for (const button of content.querySelectorAll(`[data-day="${day}"]`)) button.closest("li").querySelector("details")?.setAttribute("open", "");
    }
    content.querySelector("[data-part=ranges]").hidden = false;
    for (const gain of content.querySelectorAll("[data-gain]")) gain.disabled = false;
    const comparison = content.querySelector(".day-compare");
    if (comparison) watchComparison(comparison, previous?.querySelector(".day-compare"), views.find(view => view.isList && view.preset === "").part.children, source.ocid);
    changedOnly.checked = previous?.querySelector(".check input")?.checked ?? false;

    function update() {
        content.dataset.shown = shown;
        for (const button of buttons) button.ariaPressed = button.dataset.preset === preset;
        for (const button of ranges) button.ariaPressed = button.dataset.range === range;
        // 모든 날이 기간에 들면 그 기간의 것을 따로 그리지 않았다.
        const own = views.filter(view => view.preset === preset), within = own.some(view => view.within === range) ? range : ALL;
        for (const view of views) view.part.hidden = view.preset !== preset || (!view.isList && view.within !== within);
        const list = own.find(view => view.isList).part;
        const held = [...list.children].slice(0, own.find(view => view.within === within && view.part.dataset.rows).part.dataset.rows);
        const matching = held.filter(row => !changedOnly.checked || "changed" in row.dataset);
        const visible = new Set(matching.slice(0, shown));
        for (const row of list.children) row.hidden = !visible.has(row);
        list.hidden = matching.length === 0;
        content.querySelector(".no-days").hidden = held.length > 0;
        content.querySelector(".no-change").hidden = held.length === 0 || matching.length > 0;
        more.hidden = matching.length <= shown;
        more.textContent = `이전 기록 더 보기 (${matching.length - shown}일 남음)`;
        return matching;
    }

    /** 줄로 초점을 옮긴다. 눌러도 초점이 없는 것이라 tabIndex 를 준다. */
    const focusRow = row => {
        row.tabIndex = -1;
        row.focus({ preventScroll: true });
    };

    changedOnly.addEventListener("change", () => {
        shown = PAGE;
        update();
    });
    // toggle 은 위로 올라오지 않는다.
    content.addEventListener("toggle", ({ target }) => {
        if (target.open && target.children.length === 1) target.append(listOf(target.dataset.stats), content.querySelector("template").content.cloneNode(true));
    }, true);
    content.addEventListener("click", ({ target }) => {
        if ("preset" in target.dataset) {
            // 이미 고른 것이면 펼쳐 둔 줄을 접지 않는다.
            if (target.dataset.preset === preset) return;
            ({ preset } = target.dataset);
            shown = PAGE;
            update();
        } else if ("range" in target.dataset) {
            if (target.dataset.range === range) return;
            ({ range } = target.dataset);
            shown = PAGE;
            update();
        } else if (target.closest("[data-gain]")) {
            // 전투력이 오른 날이라 달라진 날만 보아도 있다.
            const isDay = row => row.querySelector(`[data-day="${target.closest("[data-gain]").dataset.gain}"]`);
            shown = Math.max(shown, update().findIndex(isDay) + 1);
            const row = update().find(isDay);
            row.scrollIntoView({ block: "center" });
            focusRow(row);
        } else if (target === more) {
            const first = shown;
            shown += PAGE * 2;
            // 버튼이 없어지거나 저 아래로 밀리므로 새로 보인 첫 줄부터 이어 읽게 한다.
            focusRow(update()[first]);
        }
    });
    update();

    const held = previous?.contains(document.activeElement) && document.activeElement;
    if (held) queueMicrotask(() => (sameAs(content, held) ?? changedOnly).focus({ preventScroll: true }));
}

/** 빠진 가장 최근 날을 받는 버튼과 그 옆의 상태. 다 받으면 화면을 다시 그려 이 줄이 사라진다. */
function watchLacking(button, status, { ocid, basic, ...handlers }) {
    const { date, calls } = button.dataset, lacking = status.textContent;
    const show = () => {
        const filling = currentFill(), isMine = filling?.ocid === ocid && filling.date === date;
        // disabled 로 끄면 초점을 잃는다.
        button.ariaDisabled = isMine ? "true" : null;
        status.textContent = isMine ? "기록을 받는 중입니다" : noticeOf(ocid, date) || lacking + limitText(1, Number(calls));
    };
    button.addEventListener("click", async () => {
        if (button.ariaDisabled) return;
        if (currentFill()) {
            status.textContent = "다른 기록을 채우는 중입니다. 끝난 뒤 다시 눌러 주세요.";
            return;
        }
        const done = fill({ ocid, basic, date }, handlers);
        show();
        await done;
        // 받고 나서 다시 그리지 못했으면 이 줄이 남는다. 기록이 없다고 하지 않는다.
        if (noticeOf(ocid, date)) show();
        else status.textContent = "기록을 받았습니다";
    });
    show();
}

/** 두 날 비교. 날을 고를 때마다 그 두 날만 서버에 보내 견준다. 넥슨은 부르지 않는다. 고른 날과 펼친 것은 앞의 화면(before)에서 옮긴다. rows 는 모든 날의 줄이다. */
function watchComparison(part, before, rows, ocid) {
    const [start, end] = part.querySelectorAll("select"), status = part.querySelector("[data-part=compare-status]"), result = part.querySelector("[data-part=compared]");
    let comparing;
    const compare = async () => {
        comparing?.abort();
        const { signal } = comparing = new AbortController(), dates = [start.value, end.value];
        const isSame = dates[0] === dates[1];
        status.textContent = isSame ? status.dataset.same : "";
        if (isSame) {
            result.replaceChildren();
            return;
        }
        try {
            const drawn = await render("history-between", `{"records":${await readBetween(ocid, dates)}}`, signal);
            if (!signal.aborted) result.replaceChildren(drawn);
        } catch (error) {
            if (signal.aborted) return;
            result.replaceChildren();
            status.textContent = messageOf(error);
        }
    };
    const fillDays = () => {
        if (start.options.length > 0) return;
        for (const [select, name, at] of [[start, "start", 0], [end, "end", 1]]) {
            select.append(...Array.from(rows, row => new Option(row.querySelector(".day-date").textContent, row.querySelector("[data-day]").dataset.day)));
            const date = part.dataset[name], old = before?.querySelectorAll("select")[at].value;
            // 처음 값 그대로였으면 고른 것이 아니다. 그사이 기록이 늘었으면 새 처음 값으로 옮긴다.
            select.value = old && old !== before.dataset[name] ? old : date;
            // 골랐던 날의 기록이 없어졌다.
            if (!select.value) select.value = date;
        }
    };
    part.hidden = false;
    part.addEventListener("toggle", () => {
        if (!part.open) return;
        fillDays();
        compare();
    });
    part.addEventListener("change", compare);
    if (before?.open) {
        // 다시 견주는 동안 비지 않게 한다.
        result.append(...before.querySelector("[data-part=compared]").cloneNode(true).childNodes);
        fillDays();
        part.open = true;
    } else if (before) fillDays();
}

/** 달라진 스탯 "STR;40,000 → 40,500;+500|…" 의 목록. */
function listOf(stats) {
    const list = document.createElement("ul");
    list.append(...stats.split("|").map(stat => {
        const [label, text, change] = stat.split(";"), item = document.createElement("li");
        const span = (textContent, className) => Object.assign(document.createElement("span"), { textContent, className });
        item.append(span(label, "secondary"), " ", span(text, "number"), " ", span(change, `number ${change.startsWith("-") ? "loss" : "gain"}`));
        return item;
    }));
    return list;
}

const pressedIn = (content, name = "preset") => content.querySelector(`[data-${name}][aria-pressed=true]`)?.dataset[name];

/** 다시 그린 화면에서 초점이 있던 것과 같은 것. */
function sameAs(content, held) {
    for (const name of ["preset", "range"]) if (name in held.dataset) return content.querySelector(`[data-${name}="${held.dataset[name]}"]`);
    if ("gain" in held.dataset) return [...content.querySelectorAll(`[data-gain="${held.dataset.gain}"]`)].find(button => button.checkVisibility());
    const comparison = held.closest(".day-compare");
    if (comparison) return content.querySelectorAll(".day-compare :is(summary, select)")[[...comparison.querySelectorAll("summary, select")].indexOf(held)];
    if (held.matches(".more-days")) return content.querySelector(".more-days:not([hidden])");
    const receiving = held.matches("[data-part=receive]") && content.querySelector("[data-part=receive]");
    if (receiving) return receiving;
    // "이날 보기" 나 펼치는 글자이거나, "이전 기록 더 보기" 뒤에 초점을 받은 줄이다. 빠진 하루를 받은 버튼이었으면 새로 생긴 그날의 줄로 간다.
    const day = held.dataset.date ?? held.closest(".days > li")?.querySelector("[data-day]").dataset.day;
    const button = [...content.querySelectorAll(`[data-day="${day}"]`)].find(button => button.checkVisibility());
    if (!button || held.matches("[data-day]")) return button;
    const row = button.closest("li");
    if (held.matches("summary")) return row.querySelector("summary");
    row.tabIndex = -1;
    return row;
}
