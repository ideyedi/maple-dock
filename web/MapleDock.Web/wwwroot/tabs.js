// 탭 줄이 폭에 맞춰 줄어드는 차례. 데스크톱의 Characters/TabBarFit.cs 와 같은 셈이고, 옆으로 밀어 보는 줄은 두지 않는다.

// 줄의 양쪽 여백과, 탭과 버튼 사이.
const MARGINS = 12 + 12 + 8;
const TAB_GAP = 2;
// 탭 하나에서 글자를 뺀 폭: 여백 5 + 그림 22 + 사이 4 + 여백 7.
const TAB_FRAME = 38;
const ICON_TAB = 34;
const TIGHT_TAB = 32;
const BADGE = 21;
// 버튼 하나에서 글자를 뺀 폭: 여백 10 + 그림 16 + 사이 6 + 여백 10.
const ACTION_FRAME = 42;
const ICON_ACTION = 32;

/**
 * 줄일 것. action-icons 는 버튼을, tab-icons 는 탭까지 그림만 남기고, tight 는 그림만 남은 탭의 여백도 줄인다. 앞의 것은 뒤에도 남는다.
 * edge 는 줄의 여백까지 없앤다. 폭 352 에서 탭 열과 새로고침이 누르는 곳의 하한인 32px 로 꼭 들어가고, 더 좁으면 탭이 똑같이 좁아진다(320 에서 28.8px).
 * width 는 양쪽 여백까지 넣은 폭, tabTexts 와 actionText 는 글자의 폭, badges 는 배지가 있는 탭의 수다.
 */
export function fit(width, tabTexts, badges, actionText) {
    const tabs = tabTexts.reduce((sum, text) => sum + text + TAB_FRAME + TAB_GAP, badges * BADGE);
    if (MARGINS + tabs + ACTION_FRAME + actionText <= width) return "";
    if (MARGINS + tabs + ICON_ACTION <= width) return "action-icons";
    if (MARGINS + tabTexts.length * (ICON_TAB + TAB_GAP) + ICON_ACTION <= width) return "action-icons tab-icons";
    return MARGINS + tabTexts.length * TIGHT_TAB + ICON_ACTION <= width ? "action-icons tab-icons tight" : "action-icons tab-icons tight edge";
}

/** 배지가 생기거나 없어져도 탭의 폭이 달라져 다시 부른다. */
export function fitTabs() {
    const bar = document.querySelector(".bar");
    const width = bar.parentElement.clientWidth;
    // 캐릭터 화면이 숨어 있다.
    if (width === 0) return;
    const names = [...bar.querySelectorAll(".tab-name")];
    const badges = bar.querySelectorAll(".badge:not([hidden])").length;
    // 받는 동안 버튼의 글자가 길어져도 줄이 바뀌지 않게 긴 쪽으로 센다.
    // 이름은 그림 아래로 내려가면 작아지므로 탭의 글자 크기로 센다.
    const steps = bar.dataset.fit = fit(width, names.map(name => textWidth(name.parentElement, name.textContent)), badges, textWidth(bar.querySelector("#refresh"), "불러오는 중"));
    // 이름이 보이는 탭에는 같은 글의 툴팁을 띄우지 않는다.
    for (const name of names) name.parentElement.title = steps.includes("tab-icons") ? name.textContent : "";
}

function textWidth(line, text) {
    const pen = document.createElement("canvas").getContext("2d");
    const { fontWeight, fontSize, fontFamily } = getComputedStyle(line);
    pen.font = `${fontWeight} ${fontSize} ${fontFamily}`;
    return pen.measureText(text).width;
}

// 시험은 화면 없이 셈만 부른다.
if (globalThis.document) new ResizeObserver(fitTabs).observe(document.querySelector(".bar"));
