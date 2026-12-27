// 장비 탭의 "매물 추옵 계산". 캡처를 붙여넣으면 capture.js 가 읽은 값을 칸에 채우고, 급은 서버(ListingGrade.razor)가 센다.
import { render } from "./fragments.js";
import { messageOf } from "./nexon.js";

/** 이보다 기본 공격력이 높으면 무기다. 추를 세는 160제와 200제 무기는 모두 넘고, 추가옵션이 붙는 다른 장비는 넘지 않는다. */
const WEAPON_POWER = 100;
/** 숫자를 치는 동안 서버를 부르지 않는다. */
const PAUSE = 250;

/** 계산기마다 캡처를 읽는 함수. 전에 본 캐릭터의 화면은 다시 그리지 않고 되살아나므로 마지막에 그린 것만 기억하면 안 된다. */
const readers = new WeakMap();

globalThis.document?.addEventListener("paste", event => {
    const card = [...document.querySelectorAll(".listing")].find(card => card.checkVisibility());
    const file = [...event.clipboardData.files].find(file => file.type.startsWith("image/"));
    if (!readers.has(card) || !file) return;
    event.preventDefault();
    readers.get(card)(file);
});

/** 읽은 값을 칸의 값으로 바꾼다. doubts 는 확실하지 않은 칸, absent 는 캡처에 없어 0 으로 둔 칸이다. */
export function fieldsOf({ options, level }, stat, attack) {
    const power = options[attack];
    if (power?.base >= WEAPON_POWER) {
        return { kind: "weapon", values: { level: level ?? "", basic: power.base, added: power.added }, doubts: power.isSure ? [] : ["basic", "added"], absent: [] };
    }
    const found = { stat: options[stat], power, allStat: options.allStat };
    const names = Object.keys(found);
    return {
        kind: "gear",
        values: Object.fromEntries(names.map(name => [name, found[name]?.added ?? 0])),
        doubts: names.filter(name => found[name] && !found[name].isSure),
        absent: names.filter(name => !found[name]),
    };
}

/** 읽은 뒤에 알릴 말. */
export function noteOf({ doubts, absent }, unnamed, labels) {
    const list = names => names.map(name => labels[name]).join(", ");
    return [
        doubts.length ? `또렷하게 읽지 못한 값이 있습니다(${list(doubts)}). 캡처와 견주어 고쳐 주세요.` : "읽은 값이 캡처와 같은지 확인해 주세요.",
        unnamed.length ? `이름을 읽지 못한 추가옵션(${unnamed.map(value => `+${value}`).join(", ")})이 있습니다.` : "",
        absent.length ? `찾지 못한 옵션은 0으로 두었습니다(${list(absent)}).` : "",
    ].filter(Boolean).join(" ");
}

export function watchListing(gear) {
    const card = gear.querySelector(".listing");
    if (!card) return;
    const find = selector => card.querySelector(selector);
    const [body, status, result, canvas, picker, form] = [".listing-body", ".listing-status", ".listing-result", "canvas", "input[type=file]", "form"].map(find);
    const { job, stat, attack } = card.dataset;
    const labels = Object.fromEntries([...form.querySelectorAll("label")].map(label => [label.control.name, label.textContent.replace("%", "").trim()]));
    let kind, reading, grading, timer;

    function choose(next) {
        kind = next;
        for (const choice of form.querySelectorAll("[data-kind]")) choice.ariaPressed = choice.dataset.kind === kind;
        for (const fields of form.querySelectorAll("[data-for]")) fields.hidden = fields.dataset.for !== kind;
    }

    function open() {
        if (!kind) choose(gear.querySelector(".slot[aria-checked=true]")?.ariaLabel.startsWith("무기") ? "weapon" : "gear");
        body.hidden = false;
    }

    const mark = names => { for (const input of form.elements) if (input.name) input.toggleAttribute("data-doubt", names.includes(input.name)); };

    /** 칸의 숫자로 급을 다시 센다. */
    function grade(pause = PAUSE) {
        clearTimeout(timer);
        grading?.abort();
        if (body.hidden) return;
        const inputs = [...form.querySelectorAll(`[data-for=${kind}] input`)];
        if (inputs.every(input => !input.value.trim())) return result.replaceChildren();
        const wrong = inputs.find(input => !/^\d*$/.test(input.value.trim()));
        if (wrong) {
            result.textContent = `${labels[wrong.name]} 칸에는 숫자만 적어 주세요.`;
            return;
        }
        const numbers = Object.fromEntries(inputs.map(input => [input.name === "allStat" ? "all-stat" : input.name, Number(input.value)]));
        const current = gear.querySelector(".detail:not([hidden])")?.dataset.score;
        const { signal } = grading = new AbortController();
        timer = setTimeout(async () => {
            try {
                const content = await render("listing", JSON.stringify({ job, "is-weapon": kind === "weapon", ...numbers, ...current && { current: Number(current) } }), signal);
                if (!signal.aborted) result.replaceChildren(content);
            } catch (error) {
                if (!signal.aborted) result.textContent = messageOf(error);
            }
        }, pause);
    }

    async function read(file) {
        reading?.abort();
        const { signal } = reading = new AbortController();
        status.textContent = "캡처를 읽는 중입니다. 처음에는 인식기를 받느라 조금 더 걸립니다.";
        card.ariaBusy = true;
        for (const input of form.elements) if (input.name) input.value = "";
        mark([]);
        grading?.abort();
        result.replaceChildren();
        try {
            const image = await createImageBitmap(file);
            open();
            canvas.width = image.width;
            canvas.height = image.height;
            canvas.getContext("2d").drawImage(image, 0, 0);
            canvas.hidden = false;
            card.scrollIntoView({ block: "nearest" });
            const { readCapture } = await import("./capture.js");
            const found = await readCapture(image, [stat, attack, "allStat"], signal);
            if (signal.aborted) return;
            if (!Object.keys(found.options).length) {
                status.textContent = "캡처에서 옵션을 찾지 못했습니다. 장비 설명 창만 원래 크기로 캡처하거나 아래에 직접 적어 주세요.";
                return;
            }
            const fields = fieldsOf(found, stat, attack);
            choose(fields.kind);
            for (const [name, value] of Object.entries(fields.values)) form.elements[name].value = value;
            mark(fields.doubts);
            status.textContent = noteOf(fields, found.unnamed, labels);
            grade(0);
        } catch {
            if (!signal.aborted) status.textContent = "캡처를 읽지 못했습니다. 그림 파일인지, 네트워크가 이어져 있는지 확인하거나 직접 적어 주세요.";
        } finally {
            if (reading.signal === signal) card.ariaBusy = null;
        }
    }

    card.addEventListener("click", event => {
        const { act, kind: next } = event.target.closest("button")?.dataset ?? {};
        if (act === "pick") picker.click();
        if (act === "write") {
            open();
            form.querySelector("[data-for]:not([hidden]) input").focus();
        }
        if (next) {
            choose(next);
            grade(0);
        }
    });
    picker.addEventListener("change", () => {
        if (picker.files[0]) read(picker.files[0]);
        // 같은 파일을 다시 골라도 알 수 있게 비운다.
        picker.value = "";
    });
    form.addEventListener("input", event => {
        event.target.removeAttribute("data-doubt");
        grade();
    });
    form.addEventListener("submit", event => event.preventDefault());
    // 다른 장비를 고르면 견줄 것도 바뀐다. equipment.js 가 상세를 바꾼 뒤에 온다.
    for (const type of ["click", "keydown"]) gear.addEventListener(type, event => { if (event.target.closest(".slot, .choice[data-preset]")) grade(0); });
    readers.set(card, read);
}
