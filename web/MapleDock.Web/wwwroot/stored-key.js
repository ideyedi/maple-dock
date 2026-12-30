// 기억해 둔 키를 새 창에 옮기고 키와 추가한 캐릭터가 있는지 app.css 에 알린다. 첫 그리기보다 먼저 돌아야 해서 모듈로도 defer 로도 두지 않는다. 이름은 nexon.js 의 STORED_KEY, library.js 의 STORED 와 같다.
try {
    if (sessionStorage.getItem("api-key") === null) {
        const remembered = localStorage.getItem("api-key");
        if (remembered !== null) sessionStorage.setItem("api-key", remembered);
    }
} catch {
    // 저장소가 막혔으면 기억해 둔 키도 없다.
}
try {
    document.documentElement.classList.toggle("has-added", (localStorage.getItem("added") ?? "[]") !== "[]");
} catch {
    // 막혔으면 추가한 캐릭터도 없다.
}
try {
    document.documentElement.classList.toggle("has-key", sessionStorage.getItem("api-key") !== null);
} catch {
    // 막혔으면 키도 없다.
}
