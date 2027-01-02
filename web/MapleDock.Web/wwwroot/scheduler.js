// 일정 탭에서 거르기와 끝낸 수, 칸의 설명, 언제 다시 받을지. 거르는 규칙은 데스크톱의 Hexa/SchedulerModel.cs 와 같다.
import { isRecent, koreanDay } from "./nexon.js";

/** 버튼의 이름은 SchedulerPage.razor 의 Filters 와 같다. */
const FILTERS = {
    all: () => true,
    remaining: entry => entry.isRemaining,
    worth: entry => entry.isWorth,
    done: entry => entry.isDone,
    bossWeekly: entry => entry.cycle === "bossWeekly",
    bossMonthly: entry => entry.cycle === "bossMonthly",
    bossDaily: entry => entry.cycle === "bossDaily",
};

/** 묶음 하나에서 보일 항목과 끝낸 수. 끝냈는지 알 수 없는 항목은 보이되 세지 않는다. fixed 는 서버가 준 주간 보스의 수이고, 있으면 세지 않고 그것을 쓴다. */
export function arrange(entries, { filter, registeredOnly }, fixed = {}) {
    const shown = entries.filter(entry => (!registeredOnly || entry.isRegistered) && FILTERS[filter](entry));
    return { shown, done: fixed.done ?? shown.filter(entry => entry.isDone).length, total: fixed.total ?? shown.filter(entry => !entry.isUnknown).length };
}

/** 개요나 주간 보스에서 보스를 보러 왔다. title 은 목표 보스의 이름과 난이도고, loosened 는 이번만 쓰는 거르기다. 탭을 다시 열거나 거르기를 누르면 잊고 골라 둔 것으로 돌아간다. */
let sought;
export const seek = title => { sought = { title }; };
export const stopSeeking = () => { sought = undefined; };

/** 보러 온 보스를 가리는 것만 푼다. 목표 보스가 없으면 훑으러 온 것이라, 끝낸 것만 보일 때만 푼다. */
export function loosen({ filter, registeredOnly }, target) {
    if (!target) return { ...filter === "done" && { filter: "all" } };
    return { ...!FILTERS[filter](target) && { filter: "all" }, ...registeredOnly && !target.isRegistered && { registeredOnly: false } };
}

/** 받은 적이 없으면(undefined) 거짓이다. */
export const isToday = (time, now = new Date()) => time !== undefined && koreanDay(time) === koreanDay(now);

/** 주간 보스의 같은 한 주인가. 목요일 0시(한국 시각)에 새로 시작하고, 1970년 1월 1일이 목요일이다. */
export function isSameBossWeek(time, now = new Date()) {
    const weekOf = at => Math.floor((at.getTime() + 9 * 3_600_000) / (7 * 86_400_000));
    return weekOf(time) === weekOf(now);
}

/** 저절로 받을 응답의 이름. times 는 응답마다 받은 시각, triedAt 은 저절로든 새로고침이든 일정을 마지막으로 부른 시각이다. isOpening 은 창으로 돌아온 것이 아니라 탭을 연 것인가다. */
export function dueResponses(times, triedAt, now, { isOpening }) {
    const hasToday = isToday(times.scheduler, now);
    // 일정을 주간 보스에서 받았으면 보스컷에 쓰는 것이 아직 없다.
    const missing = isOpening && triedAt === undefined ? ["basic", "stat"].filter(name => times[name] === undefined) : [];
    if (hasToday && isRecent(times.scheduler, now)) return missing;
    // 실패해도 15분은 다시 부르지 않는다. 오늘 받은 것이 없으면 탭을 열 때마다 불러 본다.
    if ((hasToday || !isOpening) && isRecent(triedAt, now) && isToday(triedAt, now)) return [];
    return hasToday ? ["scheduler", ...missing] : ["scheduler", ...["basic", "stat"].filter(name => !isRecent(times[name], now))];
}

/** localStorage 의 이름. */
export const POTIONS = "potions";
/** 처음 켜져 있는 흙도핑. Core 의 Potion.Cheap 과 같다. */
const CHEAP = ["seiram", "extreme", "red-star"];
/** 별 물약과 비약, 무기 제련을 합쳐 쓸 수 있는 수. Core 의 Potion.Slots 와 같다. */
const SLOTS = 2;

/** 보스컷과 허수딜 기록에서 켠 물약의 이름. 켠 차례대로이고 모든 캐릭터가 함께 쓴다. 저장된 값이 없거나 깨졌으면 흙도핑이다. */
export function readPotions() {
    if (unsaved) return unsaved;
    try {
        const saved = JSON.parse(localStorage.getItem(POTIONS));
        if (Array.isArray(saved) && saved.every(id => typeof id === "string")) return saved;
    } catch {
        // 저장소가 막혔거나 값이 깨졌다.
    }
    return CHEAP;
}

/** 저장소가 막혔거나 가득 차 쓰지 못한 것. 창을 닫을 때까지 남는다. */
let unsaved;

export function savePotions(ids) {
    try {
        localStorage.setItem(POTIONS, JSON.stringify(ids));
        unsaved = undefined;
    } catch {
        unsaved = ids;
    }
}

/** 켠 차례대로 함께 쓸 수 있는 것만 남긴다. 겹치면 나중에 켠 것이 남고, 자리가 모자라면 먼저 켠 것부터 끈다. 앞 배포에서 저장한 것도 거친다. Core 의 Potion.Of 와 같은 규칙이다. potions 는 이름마다의 { kinds, takesSlot } 이다. */
export function fitPotions(ids, potions) {
    let kept = [];
    for (const id of new Set(ids)) {
        if (!potions.has(id)) continue;
        const { kinds, takesSlot } = potions.get(id);
        kept = kept.filter(other => !potions.get(other).kinds.some(kind => kinds.includes(kind)));
        const slotted = kept.filter(other => potions.get(other).takesSlot);
        if (takesSlot && slotted.length === SLOTS) kept = kept.filter(other => other !== slotted[0]);
        kept.push(id);
    }
    return kept;
}

/** localStorage 의 이름. choices.js 는 아는 것만 골라 저장하므로, 배포 전부터 열려 있던 창이 지우지 않게 따로 둔다. */
const FILTER = "schedule-filter";
/** 저장소가 막혔거나 가득 차 쓰지 못한 거르기. 창을 닫을 때까지 남는다. */
let unsavedFilter;

/** 골라 둔 거르기. 모든 캐릭터가 함께 쓴다. 저장된 값이 없거나 깨졌으면 모두 보인다. */
export function readFilter() {
    if (unsavedFilter) return unsavedFilter;
    let saved;
    try {
        saved = JSON.parse(localStorage.getItem(FILTER));
    } catch {
        // 저장소가 막혔거나 값이 깨졌다.
    }
    return { filter: Object.keys(FILTERS).find(name => name === saved?.filter) ?? "all", registeredOnly: saved?.registeredOnly === true };
}

/** 바꾼 것만 넘긴다. */
export function saveFilter(change) {
    const next = { ...readFilter(), ...change };
    try {
        localStorage.setItem(FILTER, JSON.stringify(next));
        unsavedFilter = undefined;
    } catch {
        unsavedFilter = next;
    }
}

/** 물약을 켜거나 끈다. */
export const togglePotion = (ids, id, potions) => fitPotions(ids.includes(id) ? ids.filter(other => other !== id) : [...ids, id], potions);

/** 보스의 제목으로 내린다. isSeeking 이면 목표 보스의 칸으로 바로 간다. 보스가 없는 일정이면 그대로 둔다. */
export function showBosses(schedule, isSeeking) {
    const target = isSeeking && schedule.querySelector(".sought .tip");
    if (target) {
        target.scrollIntoView({ block: "center" });
        target.focus({ preventScroll: true });
        return;
    }
    const bosses = schedule.querySelector(".bosses");
    bosses?.scrollIntoView();
    bosses?.querySelector("h3").focus({ preventScroll: true });
}

/** 접고 펼친 것은 화면에만 있어, 새로 받은 화면으로 바뀔 때 앞의 것(previous)에서 옮긴다. redraw 는 지금 켠 물약으로 이 탭을 다시 그려 준다. 돌려주는 것은 골라 둔 거르기와 물약에 화면을 다시 맞추는 함수다. */
export function watchSchedule(schedule, previous, redraw) {
    const all = selector => [...schedule.querySelectorAll(selector)];
    // 닉네임으로 추가한 캐릭터에는 일정이 없어 이 칸도 없다.
    const registered = schedule.querySelector(".schedule-top input");
    const buttons = all("[data-filter]");
    const bosses = schedule.querySelector(".bosses");
    const sections = all(".panel").map(section => ({ section, fixed: numbersOf(section.dataset), entries: [...section.querySelectorAll(".entries > li")].map(entryOf) }));

    function update() {
        const saved = readFilter();
        // 스탯이 없으면 "해볼 만"이 없다. 저장한 것은 두어 다른 캐릭터에서 그대로 쓴다.
        const picked = { filter: buttons.some(button => button.dataset.filter === saved.filter) ? saved.filter : "all", registeredOnly: Boolean(registered) && saved.registeredOnly };
        const cells = sections.find(({ section }) => section === bosses)?.entries ?? [], target = sought && cells.find(({ title }) => title === sought.title);
        // 푼 것은 그대로 둔다. 물약을 바꿔 목표가 "해볼 만"에 들어도 보던 목록이 바뀌지 않는다.
        if (sought) sought.loosened = { ...loosen(picked, target), ...sought.loosened };
        for (const entry of cells) entry.item.classList.toggle("sought", entry === target);
        const { filter, registeredOnly } = { ...picked, ...sought?.loosened };
        if (registered) registered.checked = registeredOnly;
        for (const button of buttons) button.ariaPressed = button.dataset.filter === filter;
        for (const { section, fixed, entries } of sections) {
            const { shown, done, total } = arrange(entries, { filter: section === bosses ? filter : "all", registeredOnly }, fixed);
            for (const entry of entries) entry.item.hidden = !shown.includes(entry);
            section.querySelector(".entries").hidden = shown.length === 0;
            // 보스는 버튼이 있어 비어도 묶음을 둔다.
            if (section === bosses) section.querySelector(".bosses-empty").hidden = shown.length > 0;
            else section.hidden = shown.length === 0;
            const count = section.querySelector(".done-count");
            count.textContent = `${done} / ${total} 완료`;
            count.classList.toggle("warning", done === total);
            // 레벨이 낮은 캐릭터는 보스가 있어도 전체가 0 으로 온다.
            const gauge = section.querySelector(".gauge");
            count.hidden = total <= 0;
            gauge.toggleAttribute("hidden", total <= 0);
            gauge.querySelector(".fill").setAttribute("width", `${total > 0 ? Math.min(done / total, 1) * 100 : 0}%`);
        }
        schedule.querySelector(".schedule-empty").hidden = sections.some(({ section }) => !section.hidden);
    }

    const fold = schedule.querySelector("[data-fold]");
    const unfold = isOpen => {
        fold.ariaExpanded = isOpen;
        schedule.querySelector(".potions").hidden = !isOpen;
    };
    if (fold) unfold(previous?.querySelector("[data-fold]")?.ariaExpanded === "true");
    const help = schedule.querySelector(".cut-help details");
    if (help) help.open = previous?.querySelector(".cut-help details")?.open ?? false;

    registered?.addEventListener("change", () => {
        stopSeeking();
        saveFilter({ registeredOnly: registered.checked });
        update();
    });
    const refit = watchPotions(schedule, redraw, fresh => {
        // 칸의 차례는 같다. 얼굴과 초점, 스크롤이 그대로 남게 달라지는 것만 바꾼다.
        const cells = [...fresh.querySelectorAll(".bosses .entries > li")];
        for (const [index, entry] of sections.find(({ section }) => section === bosses).entries.entries()) {
            const cell = cells[index];
            for (const part of [".verdicts", ".cuts"]) entry.item.querySelector(part)?.remove();
            const [verdicts, cuts] = [".verdicts", ".cuts"].map(part => cell.querySelector(part));
            if (verdicts) entry.item.querySelector(".boss-top").append(verdicts);
            if (cuts) entry.item.querySelector(".boss-top").after(cuts);
            const tip = entry.item.querySelector(".tip");
            if (tip) tip.title = cell.querySelector(".tip").title;
            entry.isWorth = "worth" in cell.dataset;
        }
        update();
    });
    schedule.addEventListener("click", event => {
        const button = event.target.closest("button");
        if (!button) return;
        if ("filter" in button.dataset) {
            stopSeeking();
            saveFilter({ filter: button.dataset.filter });
            update();
        } else if (button === fold) {
            unfold(fold.ariaExpanded !== "true");
        } else if ("show" in button.dataset) {
            showBosses(schedule);
        } else if (button.popoverTargetElement) {
            const tip = button.popoverTargetElement;
            // 다른 칸을 누르면 그 칸의 아래에 다시 연다. 여는 것은 브라우저가 한다.
            if (tip.matches(":popover-open") && tip.textContent !== button.title) tip.hidePopover();
            tip.textContent = button.title;
        }
    });
    update();
    refit?.();
    return () => {
        update();
        refit?.();
    };
}

/** id 를 켜서 저절로 꺼진 것과 그 까닭. 겹치는 것이 꺼지면 자리가 나므로 까닭은 하나다. 꺼진 것이 없으면 없다. */
export function turnedOff(before, id, potions) {
    const after = togglePotion(before, id, potions), ids = before.filter(other => other !== id && !after.includes(other));
    if (ids.length === 0) return undefined;
    const isOverlapping = potions.get(ids[0]).kinds.some(kind => potions.get(id).kinds.includes(kind));
    return { ids, reason: isOverlapping ? "함께 먹을 수 없어 꺼졌습니다" : "둘까지라 먼저 고른 것이 꺼졌습니다" };
}

/** 물약을 고르는 칸(PotionPicker.razor). 누르면 켠 것(read)에서 켜거나 꺼 pick 에 넘기고, 저절로 꺼진 것을 알린다. picked 는 함께 쓸 수 있는 것만 남긴 켠 것이고, check 는 그것을 칸에 맞춘다. */
export function watchPicker(container, read, pick) {
    const boxes = [...container.querySelectorAll("[data-potion]")], notice = container.querySelector(".potion-notice");
    const potions = new Map(boxes.map(({ dataset }) => [dataset.potion, { kinds: dataset.kinds.split(" ").filter(Boolean), takesSlot: "slot" in dataset }]));
    const nameOf = id => boxes.find(({ dataset }) => dataset.potion === id).closest("label").querySelector(".potion-name").textContent;
    const picked = () => fitPotions(read(), potions);
    for (const box of boxes) box.addEventListener("change", () => {
        const before = picked(), id = box.dataset.potion, off = turnedOff(before, id, potions);
        pick(togglePotion(before, id, potions));
        if (off) notice.textContent = `${off.reason}: ${off.ids.map(nameOf).join(", ")}`;
    });
    for (const button of container.querySelectorAll("[data-pick]")) button.addEventListener("click", () => pick(button.dataset.pick === "cheap" ? CHEAP : []));
    // 그림의 오류는 위로 퍼지지 않아 내려올 때 듣는다. 빼면 이름의 첫 글자가 보인다.
    container.addEventListener("error", ({ target }) => {
        if (target.matches(".potion-art img")) target.remove();
    }, { capture: true });
    return {
        picked,
        check() {
            const ids = picked();
            for (const box of boxes) box.checked = ids.includes(box.dataset.potion);
            notice.textContent = "";
        },
    };
}

/** 물약을 켜고 끈다. 셈은 서버가 하고, 받은 화면(fresh)에서 보스 칸을 옮기는 것은 apply 가 한다. 돌려주는 것은 그사이 켠 물약이 달라졌으면 다시 셈하는 함수다. */
function watchPotions(schedule, redraw, apply) {
    const total = schedule.querySelector(".potion-total");
    if (!total) return;
    const { picked, check } = watchPicker(schedule, readPotions, pick);
    /** 화면의 숫자를 셈한 물약과, 마지막으로 셈하게 한 물약. */
    let drawn = [...schedule.querySelectorAll("[data-potion]")].filter(box => box.defaultChecked).map(box => box.dataset.potion), asked = drawn;
    /** 누른 것을 셈하지 못하면 되돌릴 물약. 마지막으로 셈한 것이거나, 셈하지 못했어도 다른 데서 고른 것이다. */
    let kept = drawn;
    let latest;

    function pick(ids) {
        savePotions(ids);
        count(ids, () => {
            // 앞의 것으로 되돌린다. 그사이 다른 데서 고른 것은 지우지 않는다.
            if (String(readPotions()) === String(ids)) savePotions(kept);
        });
    }

    async function count(ids, undo) {
        asked = ids;
        check();
        const mine = latest = {};
        try {
            const fresh = await redraw();
            // 그사이 또 눌렀거나 새 화면으로 바뀌었으면 버린다.
            if (mine !== latest || !schedule.isConnected) return;
            drawn = kept = ids;
            total.textContent = fresh.querySelector(".potion-total").textContent;
            apply(fresh);
        } catch (error) {
            if (mine !== latest || !schedule.isConnected) return;
            asked = drawn;
            undo?.();
            check();
            total.textContent = error.message;
        }
    }

    return () => {
        const ids = picked();
        if (ids.length !== asked.length || ids.some(id => !asked.includes(id))) count(kept = ids);
    };
}

/** 서버가 준 수. 없으면 속성이 없다. */
function numbersOf({ done, total }) {
    const number = text => text === undefined ? undefined : Number(text);
    return { done: number(done), total: number(total) };
}

const entryOf = item => ({
    item,
    title: item.dataset.title,
    cycle: item.dataset.cycle,
    isRegistered: "registered" in item.dataset,
    isDone: "done" in item.dataset,
    isUnknown: "unknown" in item.dataset,
    isRemaining: "remaining" in item.dataset,
    isWorth: "worth" in item.dataset,
});
