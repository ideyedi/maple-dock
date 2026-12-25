// 스킬 탭. 받은 묶음을 제자리에 끼우고, 검색과 고르기는 받아 둔 HTML 안에서 한다.
import { isRecent, receiveEach, unreadable } from "./nexon.js";

/** 그리기 전에 다른 응답을 기다리는 시간(ms). 처음 것은 빨리 보인다. */
const FIRST_GATHER = 100, GATHER = 1000;

/** 데스크톱의 SkillsModel.Rebuild 와 같은 규칙이다. group 이 비면 전체, 없어진 묶음이어도 전체다. */
export function arrange(groups, { group, query, selected }) {
    const chosen = groups.some(item => item.title === group) ? group : "";
    const text = query.trim().toLowerCase();
    const matches = skill => [skill.name, skill.effect, skill.summary].some(value => value.toLowerCase().includes(text));
    const shown = groups
        .filter(item => chosen === "" || item.title === chosen)
        .map(item => ({ title: item.title, skills: item.skills.filter(matches) }))
        .filter(item => item.skills.length > 0);
    const skills = shown.flatMap(item => item.skills);
    return { chosen, shown, selected: skills.includes(selected) ? selected : skills[0] };
}

/** page 는 서버가 그린 껍데기다. */
export function openSkills(page) {
    const all = selector => [...page.querySelectorAll(selector)];
    const find = selector => page.querySelector(selector);
    const chipSlots = all(".choices [data-resource]");
    const listSlots = all(".skill-list [data-resource]");
    const resources = listSlots.map(slot => slot.dataset.resource);
    const guides = all(".guide");
    const [content, input, clear, empty, panes, list, detail] =
        [".skills", "input", "[data-action=clear-query]", ".skills-empty", ".skill-panes", ".skill-list", ".skill-detail"].map(find);
    /** 자리마다 받은 시각. */
    const times = new Map();
    /** 자리마다 온 묶음. 스킬이 없는 자리는 들어 있지 않다. */
    const groups = new Map();
    /** 받아 두고 아직 그리지 못한 응답 { body, time }. */
    const undrawn = new Map();
    let group = "";
    let selected;
    /** 설명 칸에 있는 스킬. */
    let described;
    let isFetching = false;
    let isComposing = false;

    const isComplete = () => resources.every(name => times.has(name));

    function put(name, drawn) {
        const at = resources.indexOf(name);
        // 바꿔 끼우면 초점이 사라지므로 먼저 본다.
        const focused = [chipSlots[at], listSlots[at]].find(slot => slot.contains(document.activeElement));
        chipSlots[at].replaceChildren(...drawn.querySelectorAll(".choice"));
        listSlots[at].replaceChildren(...drawn.querySelectorAll(".skill-group"));
        const section = listSlots[at].firstElementChild;
        if (!section) {
            groups.delete(name);
            return;
        }
        const skills = [...section.querySelectorAll("li")].map(item => {
            const { content: text } = item.querySelector("template");
            const read = selector => text.querySelector(selector)?.textContent ?? "";
            return { name: read("h3"), effect: read(".skill-effect"), summary: read(".skill-summary"), item, text };
        });
        // 레벨이 오르면 값이 달라지므로 이름으로 찾는다.
        if (groups.get(name)?.skills.includes(selected)) selected = skills.find(skill => skill.name === selected.name);
        groups.set(name, { title: chipSlots[at].firstElementChild.dataset.group, section, skills });
        if (focused === chipSlots[at]) focused.firstElementChild.focus({ preventScroll: true });
        else if (focused) selected?.item.firstElementChild.focus({ preventScroll: true });
    }

    function update() {
        const sources = resources.flatMap(name => groups.get(name) ?? []);
        const { chosen, shown, selected: current } = arrange(sources, { group, query: input.value, selected });
        group = chosen;
        // 조합 중인 글자("ㅅ", "싷")에 걸러졌다고 고른 것을 바꾸지 않는다.
        if (!isComposing) selected = current;

        content.hidden = sources.length === 0;
        const guide = isFetching ? "skills-loading" : isComplete() ? "skills-none" : "skills-missing";
        for (const item of guides) item.hidden = !content.hidden || item.id !== guide;

        clear.hidden = input.value === "";
        // 조합 중인 글자에 맞는 것이 없다고 보던 목록과 설명을 지우지 않는다. 글자가 정해지면 다시 거른다.
        if (isComposing && !current) return;

        for (const chip of all(".choices .choice")) chip.ariaPressed = chip.dataset.group === chosen;
        for (const { title, section, skills } of sources) {
            const rest = shown.find(item => item.title === title)?.skills ?? [];
            section.hidden = rest.length === 0;
            section.querySelector(".skill-count").textContent = `${rest.length}개`;
            for (const skill of skills) {
                skill.item.hidden = !rest.includes(skill);
                skill.item.firstElementChild.ariaPressed = skill === current;
            }
        }
        empty.hidden = Boolean(current);
        panes.hidden = !current;
        if (!current || current === described) return;
        described = current;
        detail.firstElementChild.replaceChildren(current.text.cloneNode(true));
        detail.scrollTop = 0;
    }

    /**
     * 빠진 것과 받은 지 15분이 지난 것만 받아 차례로 그린다. call 은 넥슨 응답을, draw 는 { 이름: 응답 } 의 HTML 을 준다.
     * onChange 는 그릴 때마다 부른다. 받을 것이 없었으면 false.
     * 우리 서버가 그리지 못한 응답은 남겨 두고, 다음에 넥슨을 부르지 않고 그것부터 그린다.
     */
    async function receive(call, draw, onChange) {
        const wanted = resources.filter(name => !isRecent(times.get(name)));
        // 새로 부르는 사이에 옛 응답을 그리지 않는다.
        for (const name of wanted) if (!isRecent(undrawn.get(name)?.time)) undrawn.delete(name);
        // 이미 다 있으면 보던 목록이 거듭 바뀌지 않게 끝난 뒤에 한 번만 바꾼다.
        const isRefresh = isComplete();
        const held = [];
        let left = wanted.length, tellAllCame;
        const allCame = new Promise(resolve => tellAllCame = resolve);
        /** 받은 자료 탓에 그리지 못한 것. 다시 그려도 같아 받은 것을 두지 않는다. */
        const broken = new Set();
        /** 와 있는 것들을 한 번에 그린다. */
        const drawAll = async names => {
            const answers = names.map(name => [name, undrawn.get(name)]);
            for (const name of names) undrawn.delete(name);
            let drawn;
            try {
                drawn = await draw(Object.fromEntries(answers.map(([name, { body }]) => [name, body])));
            } catch (error) {
                if (!error.isLimited || names.length > 1) for (const [name, answer] of answers) undrawn.set(name, answer);
                if (!error.isLimited) throw error;
                // 따로는 받아 주는 크기라도 합치면 넘을 수 있다.
                if (names.length > 1) {
                    for (const name of names) await drawAll([name]);
                    return;
                }
            }
            for (const [name, { time }] of answers) {
                const part = drawn?.querySelector(`[data-resource="${name}"]`);
                if (!part) {
                    broken.add(name);
                    continue;
                }
                if (isRefresh) held.push([name, part]);
                else put(name, part);
                times.set(name, time);
            }
            onChange();
        };
        /** 그 이름부터 차례를 건너뛰지 않고 와 있는 것까지 그린다. 하나씩 그리면 서버를 열두 번 부른다. */
        const drawFrom = async first => {
            await (isRefresh ? allCame : Promise.race([allCame, new Promise(resolve => setTimeout(resolve, groups.size === 0 ? FIRST_GATHER : GATHER))]));
            const rest = wanted.slice(wanted.indexOf(first)), isCame = name => undrawn.has(name);
            // 다 왔으면 빈자리는 받지 못한 것이다.
            const missing = left === 0 ? -1 : rest.findIndex(name => !isCame(name));
            await drawAll(missing < 0 ? rest.filter(isCame) : rest.slice(0, missing));
        };
        const { failure } = await receiveEach(wanted, async (name, stopping) => {
            try {
                if (!undrawn.has(name)) undrawn.set(name, { body: await call(name, stopping), time: Date.now() });
            } finally {
                if (--left === 0) tellAllCame();
            }
        }, async name => {
            // 앞의 것을 그리는 사이에 온 것은 그때 함께 그렸다.
            if (undrawn.has(name)) await drawFrom(name);
            if (broken.has(name)) throw unreadable();
        });
        // 도중에 멈춰도 그때까지 받은 것은 보인다.
        for (const [name, drawn] of held) put(name, drawn);
        if (failure) throw failure;
        return wanted.length > 0;
    }

    page.addEventListener("click", event => {
        const button = event.target.closest("button");
        if (button?.matches(".choice")) {
            group = button.dataset.group;
        } else if (button?.matches(".skill")) {
            selected = [...groups.values()].flatMap(({ skills }) => skills).find(skill => skill.item === button.parentElement);
        } else if (button === clear) {
            input.value = "";
            input.focus();
        } else {
            return;
        }
        update();
        // 고른 묶음의 첫 줄부터 보인다.
        if (button.matches(".choice")) list.scrollTop = 0;
    });
    input.addEventListener("input", update);
    input.addEventListener("compositionstart", () => isComposing = true);
    // 조합이 끝난 뒤에는 input 이 따라오지 않는다.
    input.addEventListener("compositionend", () => {
        isComposing = false;
        update();
    });

    return {
        receive,
        isComplete,
        /** isReceiving 은 새로고침 버튼이 꺼져 있는 동안이다. 다른 탭의 받기를 기다릴 때도 들어간다. */
        update(isReceiving) {
            isFetching = isReceiving;
            update();
        },
        /** 가장 오래된 것을 받은 시각. 없으면 undefined. */
        fetchedAt: () => times.size > 0 ? new Date(Math.min(...times.values())) : undefined,
    };
}
