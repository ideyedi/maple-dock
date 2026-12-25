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

/** 묶음 하나에서 보일 항목과 끝낸 수. fixed 는 서버가 준 주간 보스의 수이고, 있으면 세지 않고 그것을 쓴다. */
export function arrange(entries, { filter, registeredOnly }, fixed = {}) {
    const shown = entries.filter(entry => (!registeredOnly || entry.isRegistered) && FILTERS[filter](entry));
    return { shown, done: fixed.done ?? shown.filter(entry => entry.isDone).length, total: fixed.total ?? shown.length };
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

/** 고른 것은 화면에만 있어, 새로 받은 화면으로 바뀔 때 앞의 것(previous)에서 옮긴다. */
export function watchSchedule(schedule, previous) {
    const all = selector => [...schedule.querySelectorAll(selector)];
    const registered = schedule.querySelector(".check input");
    const buttons = all("[data-filter]");
    const bosses = schedule.querySelector(".bosses");
    const sections = all(".panel").map(section => ({ section, fixed: numbersOf(section.dataset), entries: [...section.querySelectorAll(".entries > li")].map(entryOf) }));

    registered.checked = previous?.querySelector(".check input").checked ?? false;
    const kept = previous?.querySelector("[data-filter][aria-pressed=true]")?.dataset.filter;
    // 스탯이 없어지면 "해볼 만"이 사라진다.
    let filter = buttons.some(button => button.dataset.filter === kept) ? kept : "all";

    function update() {
        for (const button of buttons) button.ariaPressed = button.dataset.filter === filter;
        for (const { section, fixed, entries } of sections) {
            const { shown, done, total } = arrange(entries, { filter: section === bosses ? filter : "all", registeredOnly: registered.checked }, fixed);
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

    registered.addEventListener("change", update);
    schedule.addEventListener("click", event => {
        const button = event.target.closest("button");
        if (!button) return;
        if ("filter" in button.dataset) {
            ({ filter } = button.dataset);
            update();
        } else if ("show" in button.dataset) {
            bosses.scrollIntoView();
            bosses.querySelector("h3").focus({ preventScroll: true });
        } else if (button.popoverTargetElement) {
            const tip = button.popoverTargetElement;
            // 다른 칸을 누르면 닫지 않고 글만 바꾼다.
            if (tip.matches(":popover-open") && tip.textContent !== button.title) event.preventDefault();
            tip.textContent = button.title;
        }
    });
    update();
}

/** 서버가 준 수. 없으면 속성이 없다. */
function numbersOf({ done, total }) {
    const number = text => text === undefined ? undefined : Number(text);
    return { done: number(done), total: number(total) };
}

const entryOf = item => ({
    item,
    cycle: item.dataset.cycle,
    isRegistered: "registered" in item.dataset,
    isDone: "done" in item.dataset,
    isRemaining: "remaining" in item.dataset,
    isWorth: "worth" in item.dataset,
});
