import '../../.temp/pulse/plato.g.ts';
import {webgpu, fallback} from './paint.js';

async function mount(canvas) {
    let paint;
    try {
        paint = await webgpu(canvas);
        document.title = 'Pulse · WebGPU';
    } catch (err) {
        console.warn(err);
        paint = fallback(canvas);
        document.title = 'Pulse · Canvas 2D fallback';
    }
    let state = (1).OpenUI(), view = state.ViewUI();
    let x = -1, y = -1, last = performance.now();
    function step(phase, dt) {
        state = state.StepUI(view,x,y,phase,dt);
        view = state.ViewUI();
    }
    for (const [phase,name] of ['move','down','up','cancel','leave'].entries()) {
        canvas.addEventListener('pointer'+name, e => {
            if (!e.isPrimary || (phase === 1 && e.button !== 0)) return;
            const box = canvas.getBoundingClientRect();
            x = (e.clientX-box.left)*1200/box.width;
            y = (e.clientY-box.top)*740/box.height;
            if (phase === 1) canvas.setPointerCapture(e.pointerId);
            if (phase >= 3) x = y = -1;
            if (phase !== 0) step(Math.min(phase,3),0);
        });
    }
    function frame(now) {
        const scale = Math.min(3,canvas.clientWidth*devicePixelRatio/1200);
        if (canvas.width !== Math.round(1200*scale)) {
            canvas.width = Math.round(1200*scale);
            canvas.height = Math.round(740*scale);
        }
        step(0,Math.min(0.05,Math.max(0,(now-last)/1000)));
        last = now;
        canvas.style.cursor = state.Hot ? 'pointer' : 'default';
        paint(view.Items);
        requestAnimationFrame(frame);
    }
    requestAnimationFrame(frame);
}
mount(document.querySelector('canvas'));
