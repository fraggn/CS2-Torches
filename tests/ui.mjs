import assert from "node:assert/strict";
let state = {mode:-1,color:0,brightness:100,selectionToken:41}, panel, call;
globalThis.window = {
   React: {createElement: (type, props, ...children)=>({type,props,children})},
   "cs2/api": {bindValue:(group,key,def)=>{assert.equal(group,"FraggnAUT.Torches");assert.equal(state[key]===undefined,false);return key;}, useValue:key=>state[key], trigger:(...args)=>{call=args;}}
};
const {default:register} = await import('../FraggnAUT.Torches.mjs');
register({append:(where,component)=>{ assert.equal(where,"Game"); panel=component; }});
for(const m of [-1,3,200]) {state.mode=m; assert.equal(panel(),null);}
for(const m of [0,1,2]){
    state.mode=m;
    const buttons=panel().children[1].children;
    assert.equal(buttons.length,3);
    buttons.forEach(({props},i)=>{
        assert.equal(props.disabled, i===m);
        if(m!==i) {
           let stopped=false;
           props.onClick({stopPropagation:()=>stopped=true});
           assert.equal(stopped,true);
           assert.deepEqual(call,["FraggnAUT.Torches","setMode",i,41]);
        }
    })
}
console.log("PASS UI mock - hidden for invalid modes, correct disabled state, all 6 alternate clicks sent expected selection token and mode");
const listeners = new Map();
let clean;
Object.assign(window, {
    addEventListener: (key, fn) => listeners.set(key, fn),
    removeEventListener: (key, fn) => { if (listeners.get(key) === fn) listeners.delete(key); }
});
Object.assign(window.React, {
    useState: initial => [initial, () => {}],
    useRef: current => ({current}),
    useEffect: fn => { clean = fn(); }
});
function controls() {
    const picker = panel().children[2];
    return picker.type(picker.props).children;
}
const mouse = clientX => ({ clientX, button: 0, currentTarget: {
    getBoundingClientRect: () => ({left: 100, width: 200})
}, stopPropagation() {}, preventDefault() {} });
assert.ok(controls()[0].children[1].props.disabled);
state.color = 1 + 101 * 42 + 75;
const [header, hue, saturation] = controls();
hue.children[1].props.onMouseDown(mouse(200));
assert.deepEqual(call, ["FraggnAUT.Torches","setColor",1 + 101 * 180 + 75,41]);
listeners.get("mousemove")(mouse(600));
listeners.get("mouseup")({type: "mouseup", clientX: 500});
assert.equal(call[2], 1 + 101 * 360 + 75);
assert.equal(listeners.size, 0);
hue.children[1].props.onMouseDown(mouse(100));
listeners.get("mouseup")({type: "mouseup", clientX: 225});
assert.equal(call[2], 1 + 101 * 225 + 75);
saturation.children[1].props.onMouseDown(mouse(50));
assert.equal(call[2], 1 + 101 * 42);
listeners.get("blur")();
assert.equal(listeners.size, 0);
saturation.children[1].props.onMouseDown(mouse(180));
clean();
assert.equal(listeners.size, 0);
header.children[1].props.onClick(mouse(10));
assert.deepEqual(call, ["FraggnAUT.Torches","setColor",0,41]);
console.log("PASS slider events, bounds, saved hue, drag cleanup and reset");

const level = controls()[3];
assert.equal(level.children[2].children[0], "100%");
assert.equal(level.children[2].props.disabled, true);
const bar = level.children[1].props;
bar.onMouseDown(mouse(200));
assert.deepEqual(call, ["FraggnAUT.Torches","setBrightness",100,41]);
listeners.get("mouseup")({type: "mouseup", clientX: 450});
assert.equal(call[2], 200);
bar.onMouseDown(mouse(171));
listeners.get("mouseup")({type: "mouseup", clientX: 0});
assert.equal(call[2], 0);
assert.equal(listeners.size, 0);
state.brightness = 0;
const dim = controls()[3];
assert.equal(dim.children[2].children[0], "0%");
dim.children[2].props.onClick(mouse(10));
assert.deepEqual(call, ["FraggnAUT.Torches","setBrightness",100,41]);
dim.children[1].props.onMouseDown(mouse(247));
state.selectionToken = 42;
clean();
assert.equal(listeners.size, 0);
controls()[3].children[1].props.onKeyDown({...mouse(0), key: "End"});
assert.deepEqual(call, ["FraggnAUT.Torches","setBrightness",200,42]);
console.log("PASS brightness drag, endpoints, reset and selection changes");
