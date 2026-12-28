// film.js <folder with <model>.raw (the .bin unpacked), its two pictures, three/ and *.json> <scene> <out folder> <every n-th frame> [x,y,z of the camera] [model=grizzly&tint=1,1,1&size=1]
const {chromium}=require('playwright'),http=require('http'),fs=require('fs'),path=require('path');
const [,,dir,scene,out,every,eye,look='']=process.argv;
(async()=>{
  const type={'.js':'text/javascript','.html':'text/html'};
  const server=http.createServer((q,r)=>{const f=q.url.split('?')[0]==='/'?path.join(__dirname,'page.html'):path.join(dir,q.url);if(!fs.existsSync(f)){r.writeHead(404);return r.end()}r.writeHead(200,{'content-type':type[path.extname(f)]||(q.url.split('?')[0]==='/'?'text/html':'application/octet-stream')});r.end(fs.readFileSync(f))}).listen(0);
  const b=await chromium.launch({args:['--use-gl=swiftshader','--enable-unsafe-swiftshader']}),p=await b.newPage({viewport:{width:960,height:600}});
  p.on('pageerror',e=>console.log(e.message));
  await p.goto(`http://localhost:${server.address().port}/?${look}`);await p.waitForFunction('window.ok',{timeout:60000});
  if(scene==='hill')await p.evaluate('hill()');
  const frames=JSON.parse(fs.readFileSync(path.join(dir,scene+'.json')));fs.mkdirSync(out,{recursive:true});let n=0;
  const at=(eye||'-5.2,1.7,1.6').split(',').map(Number);
  for(let i=0;i<frames.length;i+=+every)fs.writeFileSync(path.join(out,String(n++).padStart(4,'0')+'.jpg'),Buffer.from((await p.evaluate(([f,a,h])=>draw(f,a,h),[frames[i],at,scene==='hill'])).split(',')[1],'base64'));
  await b.close();server.close();
})();
