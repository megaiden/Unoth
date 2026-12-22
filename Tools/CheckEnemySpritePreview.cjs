const {chromium}=require('C:/Users/Mishael/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
const path=require('path');const fs=require('fs');
(async()=>{const enemy=process.argv[2];const directory=path.resolve('Tools/ArtReview',enemy);
const browser=await chromium.launch({headless:true,executablePath:'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'});
const page=await browser.newPage({viewport:{width:1440,height:1400}});const errors=[];page.on('pageerror',e=>errors.push(e.message));
await page.goto('file:///'+path.join(directory,'directions.html').replace(/\\/g,'/'));
await page.waitForFunction(()=>views.every(v=>v.ready));
const counts=await page.evaluate(()=>views.map(v=>({state:v.seq.state,direction:v.seq.direction,frames:v.buttons.length})));
if(counts.length!==(enemy==='SpikesDemon'?28:24)||errors.length)throw Error(JSON.stringify({counts,errors}));
for(const direction of ['Down','Left','Right','Up']){await page.selectOption('#direction',direction);await page.waitForTimeout(160);await page.screenshot({path:path.join(directory,'Preview_'+direction+'.png'),fullPage:true});}
fs.writeFileSync(path.join(directory,'PreviewChecks.json'),JSON.stringify({views:counts,errors,source:'Browser playback of original PNG pixels; not a Unity gameplay test'},null,2));
await browser.close();console.log(enemy+': '+counts.length+' loaded directional playback views; no browser errors');})();
