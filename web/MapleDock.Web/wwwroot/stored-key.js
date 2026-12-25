// 키가 있는 창을 새로고침했을 때, 모듈이 올 때까지 키 화면이 비치지 않게 한다. 첫 그리기보다 먼저 돌아야 해서 모듈로도 defer 로도 두지 않는다.
try {
    // 이름은 nexon.js 의 STORED_KEY 와 같다. 화면은 app.css 가 바꾼다.
    document.documentElement.classList.toggle("has-key", sessionStorage.getItem("api-key") !== null);
} catch {
    // 저장소가 막혔으면 키도 없다.
}
