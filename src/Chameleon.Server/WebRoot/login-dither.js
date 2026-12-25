// The dithered background of the login page. A plain script, not part of the client build.
// Expects a `#visual` container holding a `#bg` canvas.
(() => {
  const visual = document.getElementById('visual');
  const canvas = document.getElementById('bg');
  if (!visual || !canvas) return;
  const gl = canvas.getContext('webgl2', { alpha: false, antialias: false, depth: false, stencil: false });
  if (!gl) { visual.style.background = '#080808'; return; }

  const MAX_TRAIL = 16, MAX_RIPPLES = 4, INTRO_SECONDS = 1.8, RIPPLE_SECONDS = 1.6;
  const S = { waveSpeed: 0.05, waveFrequency: 3, waveAmplitude: 0.3, waveColor: [0.5, 0.5, 0.5], bg: [0, 0, 0], colorNum: 4, pixelSize: 2, mode: 0, effect: 0, mouseRadius: 0.25, mouseStrength: 1, trail: 0.5, scale: 1, contrast: 1, brightness: 0 };
  const reduce = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  const VERTEX = `#version 300 es
in vec2 aPosition;
void main(){gl_Position=vec4(aPosition,0.0,1.0);}`;
  const WAVE = `#version 300 es
precision highp float;
precision highp int;
uniform vec2 uResolution;uniform float uCell;uniform float uTime;uniform float uWaveSpeed;uniform float uWaveFrequency;uniform float uWaveAmplitude;uniform float uScale;uniform float uContrast;uniform float uBrightness;uniform int uEffect;uniform float uRadius;uniform float uStrength;uniform vec3 uTrail[${MAX_TRAIL}];uniform int uTrailCount;uniform vec4 uRipples[${MAX_RIPPLES}];uniform int uRippleCount;uniform float uIntro;uniform float uReach;
out vec4 outColor;
vec4 mod289(vec4 x){return x-floor(x*(1.0/289.0))*289.0;}
vec4 permute(vec4 x){return mod289(((x*34.0)+1.0)*x);}
vec4 taylorInvSqrt(vec4 r){return 1.79284291400159-0.85373472095314*r;}
vec2 fade(vec2 t){return t*t*t*(t*(t*6.0-15.0)+10.0);}
float cnoise(vec2 P){
vec4 Pi=floor(P.xyxy)+vec4(0.0,0.0,1.0,1.0);
vec4 Pf=fract(P.xyxy)-vec4(0.0,0.0,1.0,1.0);
Pi=mod289(Pi);
vec4 ix=Pi.xzxz;vec4 iy=Pi.yyww;vec4 fx=Pf.xzxz;vec4 fy=Pf.yyww;
vec4 i=permute(permute(ix)+iy);
vec4 gx=fract(i*(1.0/41.0))*2.0-1.0;
vec4 gy=abs(gx)-0.5;
vec4 tx=floor(gx+0.5);
gx=gx-tx;
vec2 g00=vec2(gx.x,gy.x);vec2 g10=vec2(gx.y,gy.y);vec2 g01=vec2(gx.z,gy.z);vec2 g11=vec2(gx.w,gy.w);
vec4 norm=taylorInvSqrt(vec4(dot(g00,g00),dot(g01,g01),dot(g10,g10),dot(g11,g11)));
g00*=norm.x;g01*=norm.y;g10*=norm.z;g11*=norm.w;
float n00=dot(g00,vec2(fx.x,fy.x));float n10=dot(g10,vec2(fx.y,fy.y));
float n01=dot(g01,vec2(fx.z,fy.z));float n11=dot(g11,vec2(fx.w,fy.w));
vec2 fadeXY=fade(Pf.xy);
vec2 nx=mix(vec2(n00,n01),vec2(n10,n11),fadeXY.x);
return 2.3*mix(nx.x,nx.y,fadeXY.y);
}
float fbm(vec2 p){float value=0.0;float amp=1.0;
for(int i=0;i<4;i++){value+=amp*abs(cnoise(p));p*=uWaveFrequency;amp*=uWaveAmplitude;}
return value;}
float pattern(vec2 p){vec2 p2=p-uTime*uWaveSpeed;return fbm(p+fbm(p2));}
void main(){
vec2 corner=(gl_FragCoord.xy-0.5)*uCell;
vec2 uv=corner/uResolution-0.5;
uv.x*=uResolution.x/uResolution.y;
float touch=0.0;
for(int i=0;i<${MAX_TRAIL};i++){if(i>=uTrailCount)break;vec3 point=uTrail[i];float reach=uRadius*mix(0.55,1.0,point.z);touch=max(touch,point.z*(1.0-smoothstep(0.0,reach,length(uv-point.xy))));}
vec2 warp=vec2(0.0);float ring=0.0;
for(int i=0;i<${MAX_RIPPLES};i++){if(i>=uRippleCount)break;vec4 ripple=uRipples[i];vec2 delta=uv-ripple.xy;float dist=length(delta);
float life=clamp(ripple.z/${RIPPLE_SECONDS.toFixed(2)},0.0,1.0);
float wave=exp(-pow((dist-ripple.z*0.9)/0.07,2.0))*(1.0-life)*(1.0-life)*ripple.w;
warp+=(dist>0.0001?delta/dist:vec2(0.0))*wave*0.035;ring+=wave;}
if(uEffect==2&&touch>0.0){vec3 head=uTrail[0];vec2 delta=uv-head.xy;float dist=length(delta);
warp+=(dist>0.0001?delta/dist:vec2(0.0))*sin(dist/max(uRadius,0.001)*16.0-uTime*7.0)*0.04*touch*uStrength;}
float f=pattern((uv+warp)/uScale);
if(uEffect==0)f-=0.5*touch*uStrength;
if(uEffect==1)f+=0.5*touch*uStrength;
f+=ring*0.55;
f=(f-0.5)*uContrast+0.5+uBrightness;
float show=clamp((uIntro*uReach-length(uv))/0.45,0.0,1.0);
float v=clamp(f,0.0,1.0)*show*show*(3.0-2.0*show);
outColor=vec4(floor(v*255.0)/255.0,fract(v*255.0),0.0,1.0);
}`;
  const DITHER = `#version 300 es
precision highp float;
precision highp int;
uniform sampler2D uField;uniform ivec2 uFieldSize;uniform float uCellDevice;uniform int uMode;uniform float uColorNum;uniform vec3 uWave;uniform vec3 uBackground;
out vec4 outColor;
const float bayer8[64]=float[64](
0.0/64.0,48.0/64.0,12.0/64.0,60.0/64.0,3.0/64.0,51.0/64.0,15.0/64.0,63.0/64.0,
32.0/64.0,16.0/64.0,44.0/64.0,28.0/64.0,35.0/64.0,19.0/64.0,47.0/64.0,31.0/64.0,
8.0/64.0,56.0/64.0,4.0/64.0,52.0/64.0,11.0/64.0,59.0/64.0,7.0/64.0,55.0/64.0,
40.0/64.0,24.0/64.0,36.0/64.0,20.0/64.0,43.0/64.0,27.0/64.0,39.0/64.0,23.0/64.0,
2.0/64.0,50.0/64.0,14.0/64.0,62.0/64.0,1.0/64.0,49.0/64.0,13.0/64.0,61.0/64.0,
34.0/64.0,18.0/64.0,46.0/64.0,30.0/64.0,33.0/64.0,17.0/64.0,45.0/64.0,29.0/64.0,
10.0/64.0,58.0/64.0,6.0/64.0,54.0/64.0,9.0/64.0,57.0/64.0,5.0/64.0,53.0/64.0,
42.0/64.0,26.0/64.0,38.0/64.0,22.0/64.0,41.0/64.0,25.0/64.0,37.0/64.0,21.0/64.0);
float threshold(vec2 cell){
ivec2 c=ivec2(mod(cell,8.0));
return bayer8[c.y*8+c.x];
}
vec3 toSrgb(vec3 c){c=clamp(c,0.0,1.0);return mix(c*12.92,1.055*pow(c,vec3(1.0/2.4))-0.055,step(0.0031308,c));}
void main(){
vec2 cell=floor(gl_FragCoord.xy/uCellDevice);
vec4 sampleValue=texelFetch(uField,clamp(ivec2(cell),ivec2(0),uFieldSize-1),0);
float f=sampleValue.r+sampleValue.g/255.0;
float t=threshold(cell)-0.25;
float levels=max(uColorNum,1.01)-1.0;
float base=dot(uBackground,vec3(0.2126,0.7152,0.0722));
vec3 offset=(uWave-vec3(base))*f+t/levels;
float luminance=dot(uBackground+offset,vec3(0.2126,0.7152,0.0722));
offset-=mix(0.2,0.0,smoothstep(0.45,0.8,luminance));
bool rising=dot(uWave,vec3(0.2126,0.7152,0.0722))>=base;
float lower=rising?0.0:-max(uBackground.r,max(uBackground.g,uBackground.b));
float upper=rising?1.0-min(uBackground.r,min(uBackground.g,uBackground.b)):0.0;
offset=floor(clamp(offset,lower,upper)*levels+0.5)/levels;
outColor=vec4(toSrgb(uBackground+offset),1.0);
}`;
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
  function compile(type, src) { const sh = gl.createShader(type); gl.shaderSource(sh, src); gl.compileShader(sh); return gl.getShaderParameter(sh, gl.COMPILE_STATUS) ? sh : null; }
  function link(fs) {
    const v = compile(gl.VERTEX_SHADER, VERTEX), f = compile(gl.FRAGMENT_SHADER, fs);
    if (!v || !f) return null;
    const p = gl.createProgram(); gl.attachShader(p, v); gl.attachShader(p, f); gl.bindAttribLocation(p, 0, 'aPosition'); gl.linkProgram(p);
    if (!gl.getProgramParameter(p, gl.LINK_STATUS)) return null;
    const u = {}; const n = gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS);
    for (let i = 0; i < n; i++) { const info = gl.getActiveUniform(p, i); if (info) u[info.name.replace('[0]', '')] = gl.getUniformLocation(p, info.name); }
    return { program: p, uniforms: u };
  }
  const wave = link(WAVE), dither = link(DITHER);
  if (!wave || !dither) return;

  const buffer = gl.createBuffer(); const vao = gl.createVertexArray();
  gl.bindVertexArray(vao); gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
  gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
  const field = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, field);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
  const fb = gl.createFramebuffer();

  const view = { w: 1, h: 1, ratio: 1, cell: 1, cellCss: 1, cols: 1, rows: 1 };
  const pointer = { x: 0, y: 0, inside: false, set: false };
  const trail = [], ripples = [];
  const trailData = new Float32Array(MAX_TRAIL * 3), rippleData = new Float32Array(MAX_RIPPLES * 4);
  let time = 0, last = 0, hx = 0, hy = 0, presence = 0, reveal = reduce ? 1 : 0;

  function allocate() {
    view.cell = Math.max(1, Math.round(S.pixelSize * view.ratio));
    view.cellCss = view.cell / view.ratio;
    view.cols = Math.max(1, Math.ceil(canvas.width / view.cell));
    view.rows = Math.max(1, Math.ceil(canvas.height / view.cell));
    gl.bindTexture(gl.TEXTURE_2D, field);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, view.cols, view.rows, 0, gl.RGBA, gl.UNSIGNED_BYTE, null);
    gl.bindFramebuffer(gl.FRAMEBUFFER, fb);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, field, 0);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
  }
  function toUv(x, y) { const a = view.w / view.h; return [(x / view.w - 0.5) * a, -(y / view.h - 0.5)]; }

  function render() {
    if (Math.max(1, Math.round(S.pixelSize * view.ratio)) !== view.cell) allocate();
    let tc = 0;
    for (let i = 0; i < trail.length && tc < MAX_TRAIL; i++) { const p = trail[i]; if (p.w <= 0.01) continue; trailData.set([p.x, p.y, p.w], tc * 3); tc++; }
    let rc = 0;
    for (let i = ripples.length - 1; i >= 0 && rc < MAX_RIPPLES; i--) { rippleData.set([ripples[i].x, ripples[i].y, ripples[i].age, 1], rc * 4); rc++; }
    const eased = reveal * reveal * (3 - 2 * reveal);
    gl.bindVertexArray(vao);
    gl.bindFramebuffer(gl.FRAMEBUFFER, fb);
    gl.viewport(0, 0, view.cols, view.rows);
    gl.useProgram(wave.program);
    const w = wave.uniforms;
    gl.uniform2f(w.uResolution, canvas.width / view.ratio, canvas.height / view.ratio);
    gl.uniform1f(w.uCell, view.cellCss); gl.uniform1f(w.uTime, time);
    gl.uniform1f(w.uWaveSpeed, S.waveSpeed); gl.uniform1f(w.uWaveFrequency, S.waveFrequency);
    gl.uniform1f(w.uWaveAmplitude, S.waveAmplitude); gl.uniform1f(w.uScale, S.scale);
    gl.uniform1f(w.uContrast, S.contrast); gl.uniform1f(w.uBrightness, S.brightness);
    gl.uniform1i(w.uEffect, S.effect); gl.uniform1f(w.uRadius, S.mouseRadius); gl.uniform1f(w.uStrength, S.mouseStrength);
    gl.uniform3fv(w.uTrail, trailData); gl.uniform1i(w.uTrailCount, tc);
    gl.uniform4fv(w.uRipples, rippleData); gl.uniform1i(w.uRippleCount, rc);
    gl.uniform1f(w.uIntro, eased);
    gl.uniform1f(w.uReach, 0.5 * Math.hypot(view.w / view.h, 1) + 0.45);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    gl.viewport(0, 0, canvas.width, canvas.height);
    gl.useProgram(dither.program);
    const d = dither.uniforms;
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, field);
    gl.uniform1i(d.uField, 0); gl.uniform2i(d.uFieldSize, view.cols, view.rows);
    gl.uniform1f(d.uCellDevice, view.cell); gl.uniform1i(d.uMode, S.mode);
    gl.uniform1f(d.uColorNum, S.colorNum);
    gl.uniform3fv(d.uWave, S.waveColor); gl.uniform3fv(d.uBackground, S.bg);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
  }

  function frame(now) {
    const dt = last ? clamp((now - last) / 1000, 0.0005, 0.05) : 1 / 60;
    last = now;
    if (!reduce) time += dt;
    const engaged = pointer.inside && !reduce;
    presence += ((engaged ? 1 : 0) - presence) * (1 - Math.exp(-dt / (engaged ? 0.12 : 0.35)));
    if (pointer.set) {
      const [tx, ty] = toUv(pointer.x, pointer.y);
      const follow = 1 - Math.exp(-dt / 0.06);
      const moved = Math.hypot(tx - hx, ty - hy);
      hx += (tx - hx) * follow; hy += (ty - hy) * follow;
      const decay = Math.exp(-dt / (0.08 + S.trail * 0.7));
      trail.forEach(p => { p.w *= decay; });
      const head = trail[0];
      if (!head || Math.hypot(head.x - hx, head.y - hy) > 0.012 || moved > 0.012) trail.unshift({ x: hx, y: hy, w: presence });
      else { head.x = hx; head.y = hy; head.w = presence; }
      while (trail.length > MAX_TRAIL || (trail.length > 1 && trail[trail.length - 1].w < 0.01)) trail.pop();
    }
    for (let i = ripples.length - 1; i >= 0; i--) { ripples[i].age += dt; if (ripples[i].age >= RIPPLE_SECONDS) ripples.splice(i, 1); }
    if (reduce) reveal = 1; else if (reveal < 1) reveal = Math.min(1, reveal + dt / INTRO_SECONDS);
    render();
    if (!reduce) requestAnimationFrame(frame);
  }

  function resize() {
    const w = Math.max(1, visual.clientWidth), h = Math.max(1, visual.clientHeight);
    const ratio = Math.min(window.devicePixelRatio || 1, 2);
    view.w = w; view.h = h;
    canvas.width = Math.max(1, Math.round(w * ratio)); canvas.height = Math.max(1, Math.round(h * ratio));
    view.ratio = canvas.width / w;
    allocate(); render();
  }

  function locate(e) {
    const r = visual.getBoundingClientRect();
    pointer.x = e.clientX - r.left; pointer.y = e.clientY - r.top;
    pointer.inside = pointer.x >= 0 && pointer.y >= 0 && pointer.x <= r.width && pointer.y <= r.height;
    if (pointer.inside && !pointer.set) { const [x, y] = toUv(pointer.x, pointer.y); hx = x; hy = y; pointer.set = true; }
  }
  window.addEventListener('pointermove', locate, { passive: true });
  document.documentElement.addEventListener('pointerleave', () => { pointer.inside = false; });
  new ResizeObserver(resize).observe(visual);
  resize();
  requestAnimationFrame(frame);
})();
