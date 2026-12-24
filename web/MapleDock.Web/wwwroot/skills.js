// 스킬 탭. 받은 묶음을 제자리에 끼우고, 검색과 고르기는 받아 둔 HTML 안에서 한다.

/** 서버 데이터는 평균 15분 뒤에 반영된다. 그 안에 다시 불러도 같은 값이 온다. */
const UPDATE_INTERVAL = 15 * 60 * 1000;

const isRecent = (time, now = Date.now()) => now - time < UPDATE_INTERVAL;

/**
 * 한꺼번에 부르고(보내는 때는 callNexon 이 정한다) 결과는 names 의 차례로 하나씩 take 에 넘긴다.
 * 그 자료만의 오류면 나머지를 마저 받는다. 계속해도 소용없는 오류면 아직 보내지 않은 것을 그만두고, 보낸 것까지만 받는다.
 * take 가 돌려준 것과 오류를 함께 돌려준다.
 */
export async function receiveEach(names, call, take = (name, result) => result) {
    const stopping = new AbortController();
    const received = {};
    let failure;
    const fail = error => {
        // 멈춘 뒤의 오류는 멈춰서 난 것이거나 같은 까닭이다.
        if (stopping.signal.aborted) return;
        if (error.isLimited) {
            failure ??= error;
        } else {
            failure = error;
            stopping.abort();
        }
    };
    // 차례가 오기 전에 난 오류도 바로 나머지를 멈춘다.
    const calls = names.map(name => call(name, stopping.signal).then(result => ({ result }), fail));
    for (const [index, name] of names.entries()) {
        const answer = await calls[index];
        if (!answer) continue;
        try {
            received[name] = await take(name, answer.result);
        } catch (error) {
            fail(error);
            if (!error.isLimited) break;
        }
    }
    return { received, failure };
}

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
    const [content, input, clear, empty, panes, detail] =
        [".skills", "input", "[data-action=clear-query]", ".skills-empty", ".skill-panes", ".skill-detail"].map(find);
    /** 자리마다 받은 시각. */
    const times = new Map();
    /** 자리마다 온 묶음. 스킬이 없는 자리는 들어 있지 않다. */
    const groups = new Map();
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
        clear.hidden = input.value === "";
        empty.hidden = Boolean(current);
        panes.hidden = !current;
        if (!current || current === described) return;
        described = current;
        detail.firstElementChild.replaceChildren(current.text.cloneNode(true));
        detail.scrollTop = 0;
    }

    /**
     * 빠진 것과 받은 지 15분이 지난 것만 받아 차례로 그린다. call 은 넥슨 응답을, draw 는 그 묶음의 HTML 을 준다.
     * onChange 는 하나를 그릴 때마다 부른다. 넥슨을 하나도 부르지 않았으면 false.
     */
    async function receive(call, draw, onChange) {
        const wanted = resources.filter(name => !isRecent(times.get(name)));
        // 이미 다 있으면 보던 목록이 거듭 바뀌지 않게 끝난 뒤에 한 번만 바꾼다.
        const isRefresh = isComplete();
        const held = [];
        const { failure } = await receiveEach(wanted, call, async (name, body) => {
            const time = Date.now();
            const drawn = await draw(name, body);
            if (isRefresh) held.push([name, drawn]);
            else put(name, drawn);
            times.set(name, time);
            onChange();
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
