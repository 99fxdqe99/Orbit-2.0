const vm=require('vm'),fs=require('fs'),assert=require('assert');
const js=fs.readFileSync('Dashboard.cs','utf8').split('<script>')[1].split('</script>')[0];
let n=0;
function run(zone,lang,actual,actualLang,date,expect){
process.env.TZ=actual;const nodes={out:{children:[],appendChild(x){this.children.push(x)}},summary:{}};
const context={navigator:{language:actualLang},document:{getElementById:id=>nodes[id],createElement:()=>({children:[],dataset:{},appendChild(x){this.children.push(x)}})}};
vm.runInNewContext(js.replace('@LANG',lang).replace('@ZONE',zone).replace('new Date()', "new Date('"+date+"')"),context);
assert.deepStrictEqual(nodes.out.children.map(s=>s.children[0].dataset.state).join(','),expect);n++}
for(const date of ['2026-01-15T23:50:00Z','2026-07-15T00:01:00Z','2026-03-08T07:01:00Z','2026-11-01T06:01:00Z']){
for(const z of ['America/New_York','America/Chicago','America/Denver','America/Los_Angeles','Europe/London','Asia/Tokyo','Asia/Singapore','Europe/Berlin','Asia/Shanghai'])run(z,'en-US',z,'en-US',date,'ok,ok,ok');
run('Asia/Tokyo','ja-JP','America/New_York','en-US',date,'warn,warn,warn');
run('Asia/Singapore','en-SG','Asia/Shanghai','en-SG',date,'ok,warn,ok');
run('','','Asia/Tokyo','ja-JP',date,'auto,auto,auto');
run('Invalid/Zone','en-US','America/New_York','en-US',date,'ok,warn,warn');
}
console.log(n+' tests passed')
