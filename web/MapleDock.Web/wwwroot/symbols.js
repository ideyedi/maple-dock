// 심볼 탭에서 하루에 얻는 수. 캐릭터의 이름표마다 이 브라우저에만 두고, 셈과 글은 데스크톱의 SymbolDaily 와 같다.

const STORED = "symbols";

const isObject = value => typeof value === "object" && value !== null && !Array.isArray(value);

function read() {
    try {
        const saved = JSON.parse(localStorage.getItem(STORED));
        if (isObject(saved)) return saved;
    } catch {
        // 저장소가 막혔거나 값이 깨졌다.
    }
    return {};
}

/** 막힌 저장소에는 두지 못한다. 적은 것은 이 창에만 남는다. */
function save(label, daily) {
    try {
        localStorage.setItem(STORED, JSON.stringify({ ...read(), [label]: daily }));
    } catch {
        return false;
    }
    return true;
}

/** 그 캐릭터의 { arcane, authentic }. 적은 숫자 그대로다. */
export const dailyOf = label => isObject(read()[label]) ? read()[label] : undefined;

/** 같은 캐릭터의 이름표가 from 에서 to 로 바뀌었을 때 옮긴다. 이미 있으면 둘 다 그대로 둔다. */
export function moveDaily(from, to) {
    const daily = dailyOf(from);
    if (daily && !dailyOf(to) && save(to, daily)) save(from, undefined);
}

/** 다음 레벨까지 걸리는 날. */
export const daysText = (left, daily) => Number(daily) > 0 ? `약 ${Math.ceil(left / Number(daily)).toLocaleString("en-US")}일` : "";

/** 저장하지 못한 것만 picks 에 두어 다시 그릴 때 잇는다. 늘 두면 다른 창에서 고친 것을 옛것으로 덮는다. labelOf 는 지금의 이름표다. */
export function watchSymbols(content, picks, labelOf) {
    for (const input of content.querySelectorAll("[data-daily]")) {
        const kind = input.dataset.daily, guide = input.nextElementSibling;
        // 배포 전부터 열려 있던 창에서는 적어도 저장되지 않아 숨겨 보낸다.
        input.parentElement.hidden = false;
        const show = () => {
            input.value = input.value.replace(/\D/g, "");
            guide.hidden = Number(input.value) > 0;
            for (const days of input.closest("section").querySelectorAll("[data-left]")) days.textContent = daysText(Number(days.dataset.left), input.value);
        };
        input.value = String({ ...dailyOf(labelOf()), ...picks.daily }[kind] ?? "");
        input.addEventListener("input", () => {
            show();
            const daily = { ...picks.daily, [kind]: input.value };
            picks.daily = save(labelOf(), { ...dailyOf(labelOf()), ...daily }) ? undefined : daily;
        });
        show();
    }
}
