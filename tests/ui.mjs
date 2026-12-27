import assert from "node:assert/strict";
let state = {areaModel:"",placementModel:"",cityCount:-1,clipboard:-1,placement:-1,areaTicket:0,areaStyle:-1,areaPoints:"",batchMessage:"",mode:-1,color:0,brightness:100,selectionToken:41}, panel, call;
globalThis.window = {
   React: {useState:v=>[v,()=>{}],createElement: (type, props, ...children)=>({type,props,children})},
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

const toggle = () => panel().children[0].children[1];
assert.equal(toggle().children[0], "Extra");
assert.equal(toggle().props["aria-expanded"], false);
assert.equal(toggle().children[1].props.style.transform, "rotate(45deg)");
window.React.useState = initial => [initial === false ? true : initial, () => {}];
assert.equal(toggle().props["aria-expanded"], true);
assert.equal(toggle().children[1].props.style.transform, "rotate(225deg)");
function batch(mask, copied = -1, scope = 1) {
    const view = panel().children[3];
    return view.type({...view.props, copied, mask, scope}).children;
}
const invoke = b => b.props.onClick(mouse(50));
const copy = batch(1)[2];
assert.equal(copy.children[1].props.disabled, true);
invoke(copy.children[0]);
assert.deepEqual(call, ["FraggnAUT.Torches","copyStyle",42]);
for(let mask=1; mask<=7; ++mask){
    const controls=batch(mask, 22195);
    invoke(controls[2].children[1]);
    assert.deepEqual(call, ["FraggnAUT.Torches","pasteStyle",mask,42]);
    invoke(controls[6]);
    assert.deepEqual(call, ["FraggnAUT.Torches","startPlacement",mask,1,42]);
    invoke(controls[5].children[0]);
    assert.deepEqual(call, ["FraggnAUT.Torches","beginArea",mask,1,42]);
}
invoke(batch(7, 22195, 1)[5].children[1]);
assert.deepEqual(call,["FraggnAUT.Torches","beginArea",7,2,42]);
invoke(batch(7, 22195, 0)[6]);
assert.deepEqual(call,["FraggnAUT.Torches","startPlacement",7,0,42]);
assert.equal(batch(7, 22195, 0)[5].children[1],false);
assert.equal(panel().children[3].props.mask, 7);
assert.equal(panel().children[3].props.scope, 1);
assert.deepEqual(batch(7)[4].children.map(b=>b.props["aria-pressed"]), [true, false]);
assert.deepEqual(batch(7, -1, 0)[4].children.map(b=>b.props["aria-pressed"]), [false, true]);
state.placement=67131059;
state.mode=-1;
const stop = panel().children[0].children[1];
assert.equal(stop.children[0], "\u00d7");
assert.ok(stop.props["aria-label"].startsWith("Stop"));
invoke(stop);
assert.deepEqual(call, ["FraggnAUT.Torches","stopPlacement",state.placement]);
state.placement=-1;
state.areaTicket=12;state.areaStyle=67131059;
state.areaPoints="2000,2000 8000,2000 2000,8000 8000,8000 5000,5000";
const store=[],refs=[];
let index=0, refIndex=0;
window.React.useState = initial => {
    const i=index++;
    if (i>=store.length) store.push(initial);
    return [store[i], value => {store[i]=typeof value==="function" ? value(store[i]) : value;}];
};
window.React.useRef = initial => refs[refIndex++] ??= {current:initial};
window.React.useMemo = fn => fn();
function draw(){
    index=refIndex=0;
    if(clean) clean();
    const area=panel();
    return area.type(area.props);
}
const point=(x,y,button=0)=>({...mouse(x),clientY:y,button,currentTarget:{getBoundingClientRect:()=>({left:0,top:0,width:1000,height:1000})}});
const click=(x,y,b=0)=>draw().props.onMouseDown(point(x,y,b));
const toolbar=()=>draw().children.at(-1).children;
const confirm=()=>invoke(toolbar().at(-1));
const brush=()=>invoke(toolbar()[1].children[0].children[1]);
const clearAll=()=>invoke(toolbar()[2]);
assert.equal(toolbar().at(-1).props.disabled,true);
click(100,100);click(900,100);click(880,840);click(880,840,2);
click(900,300);click(300,300);click(300,900);click(100,900);
assert.equal(toolbar().at(-1).props.disabled,true);
click(101,102);
confirm();
assert.deepEqual(call,["FraggnAUT.Torches","applyArea","11100",12]);
brush();
click(800,800);
draw().props.onMouseUp(point(800,800));
confirm();
assert.deepEqual(call,["FraggnAUT.Torches","applyArea","11110",12]);
click(200,800,2);
draw().props.onMouseUp(point(200,800,2));
confirm();
assert.deepEqual(call,["FraggnAUT.Torches","applyArea","11010",12]);
clearAll();
assert.equal(toolbar().at(-1).props.disabled,true);
click(950,950);
draw().props.onMouseUp(point(50,50));
confirm();
assert.deepEqual(call,["FraggnAUT.Torches","applyArea","10011",12]);
listeners.get("keydown")({...mouse(0),key:"Escape"});
assert.deepEqual(call,["FraggnAUT.Torches","cancelArea",12]);
state.cityCount=18;
state.areaPoints="";
confirm();
assert.deepEqual(call,["FraggnAUT.Torches","applyArea","",12]);
clean();
assert.equal(listeners.size,0);
console.log("PASS copy/paste, stop, concave area, undo, brush add/remove, fast stroke, escape and city confirmation");
