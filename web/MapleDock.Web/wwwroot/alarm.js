// 창을 가려도 늦어지지 않는 타이머. nexon.js 가 Worker 로 띄운다. 받은 시간(ms)이 지나면 한 번 알리고, 그 전에 새로 받으면 앞의 것은 잊는다.
let timer;

self.addEventListener("message", ({ data }) => {
    clearTimeout(timer);
    timer = setTimeout(() => self.postMessage(null), data);
});
