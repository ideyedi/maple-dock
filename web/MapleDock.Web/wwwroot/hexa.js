// HEXA 탭의 목표 레벨과 가진 조각, 세팅 탭의 하이퍼스탯 프리셋. 목표에 드는 수는 서버가 적어 둔 것(HexaPage.razor)을 더하기만 하고, 글은 데스크톱의 HexaGoal 과 같다.

const number = value => value.toLocaleString("en-US");
const amount = ([erda, fragments]) => `솔 에르다 ${number(erda)}, 조각 ${number(fragments)}`;

/** 글이 그대로면 두어 화면 읽기가 다시 읽지 않는다. */
const write = (slot, text) => {
    if (slot.textContent !== text) slot.textContent = text;
};

/** 세팅 탭의 하이퍼스탯. 누른 프리셋의 상승량을 보인다. 고르지 않았으면 서버가 그린 적용 중인 것 그대로다. */
export function watchHyper(content, picks) {
    const hyper = content.querySelector(".hyper"), buttons = [...hyper?.querySelectorAll("[data-hyper]") ?? []];
    const choose = number => {
        for (const button of buttons) button.ariaPressed = String(button.dataset.hyper === number);
        for (const row of hyper.querySelectorAll("tr")) {
            const cells = [...row.cells];
            for (const cell of cells.slice(1, -1)) cell.classList.toggle("active", cells.indexOf(cell) === Number(number));
            cells.at(-1).textContent = cells.at(-1).dataset[`increase-${number}`];
        }
    };
    for (const button of buttons) {
        // 배포 전부터 열려 있던 창에서는 눌러도 되지 않아 꺼서 보낸다.
        button.disabled = false;
        button.addEventListener("click", () => choose(picks.hyper = button.dataset.hyper));
    }
    if (hyper && picks.hyper) choose(picks.hyper);
}

/** 고른 목표와 적은 조각은 picks 에만 두어 저장하지 않는다. 다시 그려도 이어지고, 그사이 레벨이 닿은 목표는 풀린다. */
export function watchCores(content, picks) {
    const section = content.querySelector(".hexa-goals");
    if (!section) return;
    const input = section.querySelector(".owned-fragments input"), status = section.querySelector(".owned-fragments [role=status]"), guide = status.textContent;
    const [summary, shortage] = ["summary", "shortage"].map(part => section.querySelector(`.goal-${part}`));
    const buttons = [...section.querySelectorAll("[data-goal]")];
    const costs = JSON.parse(section.dataset.costs), goals = picks.goals ??= new Map();
    const counts = new Map();
    /** 이름과 종류로 알아본다. 둘 다 같은 것이 또 있으면 데스크톱처럼 나온 차례로 가린다. */
    const idOf = tile => {
        const name = `${tile.closest("section").querySelector("h3").textContent} ${tile.querySelector(".tile-name").textContent}`;
        counts.set(name, (counts.get(name) ?? 0) + 1);
        return `${name} ${counts.get(name)}`;
    };
    // 다 올려 칸이 없는 코어도 차례에는 든다.
    const ids = new Map([...content.querySelectorAll(".tile:not(.hexa-stat)")].map(tile => [tile, idOf(tile)]));
    const cores = [...content.querySelectorAll(".tile[data-cost]")].map(tile => {
        const select = tile.querySelector("select"), level = Number(tile.dataset.level), steps = costs[tile.dataset.cost];
        // 코어마다 적으면 응답이 길어져 고를 레벨은 여기서 채운다.
        for (let next = level + 1; next <= steps.length; next++) select.add(new Option(`Lv. ${next}`, next));
        const core = {
            tile,
            select,
            id: ids.get(tile),
            goal: () => Number(select.value),
            /** 이미 닿은 레벨은 목표가 되지 않는다. */
            reachable: goal => goal > level ? goal : 0,
            aim: goal => select.value = core.reachable(goal) || "",
            cost: () => steps[core.goal() - 1].map((total, index) => total - (steps[level - 1]?.[index] ?? 0)),
        };
        core.aim(goals.get(core.id));
        // 다시 그릴 때 character.js 가 초점이 있던 칸을 찾는다.
        select.dataset.core = core.id;
        return core;
    });

    const update = () => {
        for (const { id, goal } of cores) {
            if (goal()) goals.set(id, goal());
            else goals.delete(id);
        }
        const aimed = cores.filter(({ goal }) => goal());
        for (const core of cores) {
            const line = core.tile.querySelector(".goal-cost");
            line.hidden = !core.goal();
            line.textContent = core.goal() ? `Lv. ${core.goal()}까지: ${amount(core.cost())}` : "";
        }
        const total = aimed.map(({ cost }) => cost()).reduce((sum, cost) => sum.map((value, index) => value + cost[index]), [0, 0]);
        write(summary, aimed.length > 0 ? `코어 ${aimed.length}개의 목표까지 ${amount(total)}` : "");

        picks.fragments = input.value = input.value.replace(/\D/g, "");
        const isOwned = input.value !== "", owned = Number(input.value), lacking = total[1] - owned;
        write(shortage, aimed.length === 0 || !isOwned ? "" : lacking > 0 ? `조각 ${number(lacking)}개가 모자랍니다` : "가진 조각으로 모두 올릴 수 있습니다");
        const ready = cores.filter(({ tile }) => isOwned && Number(tile.dataset.fragments) <= owned);
        for (const core of cores) core.tile.querySelector(".gain").hidden = !ready.includes(core);
        write(status, !isOwned ? guide : ready.length > 0 ? `올릴 수 있는 코어 ${ready.length}개` : "올릴 수 있는 코어가 없습니다");

        // 한꺼번에 고른 그대로일 때만 그 버튼이 눌려 보인다.
        const levels = buttons.map(button => Number(button.dataset.goal));
        const pressed = aimed.length === 0 ? 0 : levels.find(level => cores.every(({ goal, reachable }) => goal() === reachable(level)));
        for (const [index, button] of buttons.entries()) button.ariaPressed = String(levels[index] === pressed);
    };
    input.value = picks.fragments ?? "";
    input.addEventListener("input", update);
    for (const { select } of cores) select.addEventListener("change", update);
    for (const button of buttons) button.addEventListener("click", () => {
        for (const { aim } of cores) aim(Number(button.dataset.goal));
        update();
    });
    update();
}
