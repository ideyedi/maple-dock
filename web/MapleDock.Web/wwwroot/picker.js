import { arrange, readChoices, saveChoices } from "./choices.js";

const element = id => document.getElementById(id);
const switcher = element("switcher");
const worldList = element("worlds");
const picker = element("picker");

const choices = readChoices();
/** 이번에 연 캐릭터의 그림. 카드에 직업 그림 대신 보인다. */
const looks = new Map();
let characters = [];
let active;
let showsHidden = false;

export const isEmpty = () => characters.length === 0;

/** 저절로 열 대표 캐릭터. 정하지 않았거나 숨겼으면 없다. */
export const mainCharacter = () => characters.find(character => character.label === choices.main && !choices.hidden.has(character.label));

export const activeCharacter = () => characters.find(character => character.label === active);

/** 서버가 그린 월드 목록과 카드를 놓는다. 카드에는 번호가 적혀 있고, 그 자리의 ocid 와 이름표가 그 캐릭터의 것이다. */
export function fill(content, ocids, labels) {
    characters = [...content.querySelectorAll(".card")].map(card => {
        const { character, name, world, level } = card.dataset;
        return { ocid: ocids[character], label: labels[character], name, world, level, card };
    });
    if (isEmpty()) {
        clear();
        return;
    }
    worldList.replaceChildren(content.querySelector("nav"));
    picker.replaceChildren(content.querySelector("section"));
    for (const character of characters) showLook(character);
    update();
}

export function clear() {
    characters = [];
    active = undefined;
    showsHidden = false;
    looks.clear();
    worldList.replaceChildren();
    picker.replaceChildren();
    update();
}

export function setActive(character) {
    active = character.label;
    update();
}

export function setLook(character, address) {
    looks.set(character.label, address);
    // 그사이 목록을 다시 불러왔으면 카드가 새것으로 바뀌어 있다.
    const current = characters.find(item => item.label === character.label);
    if (current) showLook(current);
}

/** 고르지 않으면 보고 있는 캐릭터의 월드를 펼친다. */
export function showWorld(name = activeCharacter()?.world ?? choices.world) {
    // 숨긴 캐릭터만 남은 월드는 줄이 없어 전체로 바뀐다.
    choices.world = arrange(characters, { ...choices, world: name }).chosen.name;
    saveChoices(choices);
    update();
    picker.querySelector(".scroll").scrollTop = 0;
    picker.querySelector("h2").focus({ preventScroll: true });
}

/** 카드의 버튼을 눌렀을 때. 캐릭터를 골랐으면 그 캐릭터를 돌려준다. */
export function press(button) {
    const character = characters.find(item => item.card === button.closest(".card"));
    switch (button.dataset.action) {
        case "pick":
            return character;
        case "main":
            choices.main = choices.main === character.label ? "" : character.label;
            break;
        case "hide":
            if (!choices.hidden.delete(character.label)) {
                choices.hidden.add(character.label);
                if (choices.main === character.label) choices.main = "";
            }
            break;
        case "toggle-hidden":
            showsHidden = !showsHidden;
            break;
    }
    saveChoices(choices);
    update();
    // 카드가 자리를 옮기면 초점을 잃는다. 접힌 곳으로 갔으면 펼치는 줄로 옮긴다.
    (button.checkVisibility() ? button : picker.querySelector(".hidden-toggle")).focus();
    return undefined;
}

function showLook({ label, card }) {
    const address = looks.get(label);
    if (!address) return;
    const look = card.querySelector(".look");
    look.src = address;
    look.hidden = false;
    card.querySelector(".job").hidden = true;
}

function update() {
    updateSwitcher();
    if (isEmpty()) return;
    const { worlds, chosen, shown, hidden } = arrange(characters, choices);

    const rows = new Map([...worldList.querySelectorAll("[data-world]")].map(row => [row.dataset.world, row]));
    for (const row of rows.values()) row.parentElement.hidden = true;
    for (const { name, count } of worlds) {
        const row = rows.get(name);
        row.querySelector(".count").textContent = count;
        markCurrent(row, name === chosen.name && !picker.hidden);
        row.parentElement.hidden = false;
        row.parentElement.parentElement.append(row.parentElement);
    }

    const chosenRow = rows.get(chosen.name);
    showWorldIcon(picker.querySelector(".world-bar .world-icon"), chosenRow);
    picker.querySelector("h2").textContent = chosenRow.querySelector(".row-title").textContent;
    picker.querySelector(".world-count").textContent = `${chosen.count}명`;

    for (const character of characters) character.card.remove();
    picker.querySelector(".shown").append(...shown.map(character => character.card));
    const hiddenCards = picker.querySelector(".hidden-cards");
    hiddenCards.append(...hidden.map(character => character.card));
    hiddenCards.hidden = !showsHidden;
    const toggle = picker.querySelector(".hidden-toggle");
    toggle.hidden = hidden.length === 0;
    toggle.textContent = `숨긴 캐릭터 ${hidden.length}명 ${showsHidden ? "접기" : "펼치기"}`;

    for (const { label, card } of [...shown, ...hidden]) {
        const isMain = label === choices.main;
        markCurrent(card, label === active);
        const star = card.querySelector(".star");
        star.textContent = isMain ? "★" : "☆";
        star.classList.toggle("main", isMain);
        star.title = star.ariaLabel = isMain ? "대표 캐릭터 해제" : "대표 캐릭터로 설정";
        card.querySelector(".hide").textContent = choices.hidden.has(label) ? "다시 보이기" : "숨기기";
    }
}

function updateSwitcher() {
    switcher.hidden = characters.every(character => choices.hidden.has(character.label));
    const character = activeCharacter();
    showWorldIcon(switcher.querySelector(".world-icon"), character?.card);
    switcher.querySelector("strong").textContent = character?.name ?? "캐릭터 선택";
    switcher.querySelector(".star").hidden = !character || character.label !== choices.main;
    switcher.querySelector(".switcher-subtitle").textContent = character ? `${character.world} · Lv.${character.level}` : "";
}

function markCurrent(item, isCurrent) {
    if (isCurrent) item.setAttribute("aria-current", "true");
    else item.removeAttribute("aria-current");
}

/** 모르는 월드에는 아이콘이 없다. */
function showWorldIcon(image, source) {
    const icon = source?.querySelector(".world-icon");
    image.hidden = !icon;
    if (icon) image.src = icon.src;
}
