// 만료 탭의 종류 고르기와 탭의 배지. 목록을 모두 받아 두어 서버를 다시 부르지 않는다.
import { fitTabs } from "./tabs.js";

/** 고른 종류의 줄만 보인다. 새로 그리면 "전체"로 돌아간다. */
export function watchKinds(content) {
    const kinds = [...content.querySelectorAll("[data-filter]")];
    const rows = [...content.querySelectorAll("[data-category]")];
    content.addEventListener("click", event => {
        const chosen = event.target.closest("[data-filter]");
        if (!chosen) return;
        const { filter } = chosen.dataset;
        for (const kind of kinds) kind.ariaPressed = kind === chosen;
        for (const row of rows) row.hidden = filter !== "" && row.dataset.category !== filter;
        const isEmpty = rows.every(row => row.hidden);
        content.querySelector(".scroll").hidden = isEmpty;
        content.querySelector(".no-match").hidden = !isEmpty;
    });
}

/** 만료 탭의 배지. count 는 만료됐거나 7일 안에 끝나는 수이고, 0 이면 배지를 숨긴다. */
export function showUrgent(count) {
    const tab = document.getElementById("tab-expiration");
    const badge = tab.querySelector(".badge");
    badge.hidden = count === 0;
    badge.textContent = count;
    tab.ariaLabel = count === 0 ? null : `${tab.querySelector(".tab-name").textContent}, 곧 만료 ${count}건`;
    fitTabs();
}
