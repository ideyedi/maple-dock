// 장비 탭에서 프리셋과 칸 고르기. 세 프리셋과 상세를 모두 받아 두어 서버를 다시 부르지 않는다.

const COLUMNS = 5;
const STEPS = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -COLUMNS, ArrowDown: COLUMNS };

/** 화살표로 옮겨 갈 칸. cells 는 화면에 놓인 순서이고 빈 자리는 false 다. 빈 자리는 건너뛰고, 더 없으면 제자리다. */
export function neighbor(cells, from, key) {
    const step = STEPS[key];
    const isInLine = at => at in cells && (Math.abs(step) === COLUMNS || Math.floor(at / COLUMNS) === Math.floor(from / COLUMNS));
    for (let at = from + step; isInLine(at); at += step) {
        if (cells[at]) return at;
    }
    return from;
}

const all = (gear, selector) => [...gear.querySelectorAll(selector)];

/** 고른 자리는 프리셋을 바꿔도 그대로다. */
function show(gear, preset, slot) {
    gear.dataset.shown = preset;
    const presets = all(gear, ".preset");
    for (const choice of all(gear, ".choice[data-preset]")) choice.ariaPressed = choice.dataset.preset === preset;
    for (const block of presets) block.hidden = block.dataset.preset !== preset;
    const cells = [...presets.find(block => !block.hidden).querySelectorAll(".slot")];
    const chosen = cells.find(cell => cell.dataset.slot === slot);
    for (const cell of cells) {
        cell.ariaChecked = cell === chosen;
        cell.tabIndex = cell === (chosen ?? cells[0]) ? 0 : -1;
    }
    const item = chosen?.dataset.item;
    for (const detail of all(gear, ".detail")) detail.hidden = detail.dataset.item !== item;
    for (const comparison of all(gear, ".comparison")) {
        comparison.hidden = comparison.dataset.slot !== slot;
        comparison.firstElementChild.hidden = item !== undefined;
        // 같은 자리도 프리셋에 따라 비었거나 한벌옷이 덮고 있다.
        if (!comparison.hidden && chosen?.dataset.empty) comparison.firstElementChild.textContent = chosen.dataset.empty;
    }
}

/** picks 의 프리셋과 칸을 보인다. 고른 적이 없으면 서버가 적어 준 것(적용 중인 프리셋의 무기)이고, 고른 프리셋이 비어 있으면 이번만 적용 중인 것이다. 비어 있어도 이 화면에서 골라 보던 것이면 그대로 둔다. */
export function showGear(gear, { preset, slot }) {
    const keeps = preset && (gear.dataset.shown === preset || gear.querySelector(`.preset[data-preset="${preset}"] [data-item]`));
    show(gear, keeps ? preset : gear.dataset.preset, slot ?? gear.dataset.slot);
}

/** 고른 것을 picks { preset, slot } 에 적는다. 캐릭터마다 하나를 넘겨, 새로 받거나 날을 옮겨 다시 그려도 남는다. */
export function watchGear(gear, picks) {
    for (const cell of all(gear, ".slot")) cell.title = cell.ariaLabel;

    gear.addEventListener("click", event => {
        const button = event.target.closest("button");
        if (!button) return;
        const { preset = picks.preset, slot = picks.slot } = button.dataset;
        Object.assign(picks, { preset, slot });
        show(gear, button.dataset.preset ?? gear.dataset.shown, slot ?? gear.dataset.slot);
        // 휴대폰에서는(app.css 와 같은 크기) 상세가 칸 아래에 있어, 화면 밖이면 이름이 보일 만큼만 민다.
        if (button.matches(".slot") && matchMedia("(max-width: 700px), (max-height: 500px)").matches) {
            gear.querySelector(".detail:not([hidden]) header, .comparison:not([hidden])").scrollIntoView({ behavior: matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth", block: "nearest" });
        }
    });
    gear.addEventListener("keydown", event => {
        const cell = event.target.closest(".slot");
        if (!cell || !(event.key in STEPS)) return;
        event.preventDefault();
        const cells = [...cell.parentElement.children];
        const next = cells[neighbor(cells.map(item => item.matches(".slot")), cells.indexOf(cell), event.key)];
        picks.slot = next.dataset.slot;
        show(gear, gear.dataset.shown, picks.slot);
        next.focus();
    });
    showGear(gear, picks);
}
