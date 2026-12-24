// 모듈을 하나라도 받지 못하면 app.js 가 돌지 않는다. 그때 멈춘 키 화면 대신 새로고침하라고 알린다. 모듈이 아니어서 그것과 상관없이 먼저 돈다.
const loadFailure = document.getElementById("load-failed");

loadFailure.querySelector("button").addEventListener("click", () => location.reload());
// 받지 못하면 script 의 error 로, 배포하는 사이에 앞뒤가 다른 모듈이 섞이면 window 의 error 로 온다. script 의 것은 위로 퍼지지 않아 내려올 때 듣는다.
window.addEventListener("error", ({ target }) => {
    if ("ready" in document.body.dataset || target !== window && target.localName !== "script") return;
    document.getElementById("key-setup").hidden = true;
    loadFailure.hidden = false;
    document.body.dataset.screen = loadFailure.id;
}, { capture: true });
