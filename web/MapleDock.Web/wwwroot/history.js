// 기록 탭의 화면. 서버가 전체와 프리셋마다의 모든 날을 그려 두고, 여기서는 고른 것을 필요한 만큼만 보인다.
export { readHistory as read } from "./records.js";

/** 줄을 한꺼번에 다 보이면 몇 년치 기록에서 느리다. 데스크톱의 HistoryModel.PageSize 와 같다. */
const PAGE = 60;

/** 화면을 붙이기 전에 부른다. 고른 것과 보이던 줄 수, 초점은 앞의 화면(previous)에서 옮긴다. */
export function watchHistory(content, previous) {
    const changedOnly = content.querySelector(".check input");
    // 기록이 없으면 안내뿐이다.
    if (!changedOnly) return;
    const views = [...content.querySelectorAll("[data-view]")].map(part => ({ part, preset: part.dataset.view }));
    const buttons = [...content.querySelectorAll("[data-preset]")];
    const more = content.querySelector(".more-days");
    const kept = previous && pressedIn(previous);
    let preset = buttons.some(button => button.dataset.preset === kept) ? kept : "";
    let shown = Number(previous?.dataset.shown ?? PAGE);
    changedOnly.checked = previous?.querySelector(".check input")?.checked ?? false;

    function update() {
        content.dataset.shown = shown;
        for (const button of buttons) button.ariaPressed = button.dataset.preset === preset;
        for (const { part, preset: own } of views) part.hidden = own !== preset;
        const list = views.find(({ part, preset: own }) => part.matches(".days") && own === preset).part;
        const matching = [...list.children].filter(row => !changedOnly.checked || "changed" in row.dataset);
        const visible = new Set(matching.slice(0, shown));
        for (const row of list.children) row.hidden = !visible.has(row);
        list.hidden = matching.length === 0;
        content.querySelector(".no-change").hidden = matching.length > 0;
        more.hidden = matching.length <= shown;
        more.textContent = `이전 기록 더 보기 (${matching.length - shown}일 남음)`;
        return matching;
    }

    changedOnly.addEventListener("change", () => {
        shown = PAGE;
        update();
    });
    content.addEventListener("click", ({ target }) => {
        if ("preset" in target.dataset) {
            // 이미 고른 것이면 펼쳐 둔 줄을 접지 않는다.
            if (target.dataset.preset === preset) return;
            ({ preset } = target.dataset);
            shown = PAGE;
            update();
        } else if (target === more) {
            const first = shown;
            shown += PAGE * 2;
            // 버튼이 없어지거나 저 아래로 밀리므로 새로 보인 첫 줄부터 이어 읽게 한다.
            const row = update()[first];
            row.tabIndex = -1;
            row.focus({ preventScroll: true });
        }
    });
    update();

    const held = previous?.contains(document.activeElement) && document.activeElement;
    if (held) queueMicrotask(() => (sameAs(content, held) ?? changedOnly).focus({ preventScroll: true }));
}

const pressedIn = content => content.querySelector("[data-preset][aria-pressed=true]")?.dataset.preset;

/** 다시 그린 화면에서 초점이 있던 것과 같은 것. */
function sameAs(content, held) {
    if ("preset" in held.dataset) return content.querySelector(`[data-preset="${held.dataset.preset}"]`);
    if (held.matches(".more-days")) return content.querySelector(".more-days:not([hidden])");
    // "이날 보기" 이거나, "이전 기록 더 보기" 뒤에 초점을 받은 줄이다.
    const isRow = held.matches(".days > li"), { day } = (isRow ? held.querySelector("[data-day]") : held).dataset;
    const button = [...content.querySelectorAll(`[data-day="${day}"]`)].find(button => button.checkVisibility());
    if (!isRow || !button) return button;
    const row = button.closest("li");
    row.tabIndex = -1;
    return row;
}
