import subprocess,socket,threading,http.server,tempfile,os,urllib.parse,concurrent.futures,pathlib
class Handler(http.server.BaseHTTPRequestHandler):
 def log_message(self,*a):pass
 def do_CONNECT(self):
  if self.path!='orbit.test:443':self.send_error(403);return
  self.send_response(200);self.end_headers()
  data=self.rfile.read(4)
  if data==b'half':
   self.connection.settimeout(4)
   self.rfile.read(1)
   __import__('time').sleep(.15)
  self.wfile.write(data+self.server.tag)
  if data==b'hold':
   self.connection.settimeout(6)
   self.wfile.write(self.rfile.read(4)+self.server.tag)
 def do_POST(self):
  self.connection.settimeout(1)
  try:
   if self.headers.get("Transfer-Encoding")=="chunked":
    data=b""
    while True:
     n=int(self.rfile.readline(),16)
     data+=self.rfile.read(n);self.rfile.readline()
     if not n:break
   else:data=self.rfile.read(int(self.headers['Content-Length']))
  except: data=b'missing'
  self.reply(data)
 def reply(self,d):
  self.send_response(200);self.send_header("Content-Type","text/html");self.send_header('Content-Length',str(len(d)));self.end_headers();self.wfile.write(d)
 def do_GET(self):
  u=urllib.parse.urlsplit(self.path)
  if u.path=='/slow':
   self.send_response(200);self.end_headers()
   self.wfile.write(b'start');self.wfile.flush()
   __import__('time').sleep(1)
   self.wfile.write(b'end');return
  if u.path=='/wait':
   self.server.entered.set()
   self.connection.settimeout(4)
   if self.connection.recv(1)==b'':self.server.finished.set()
   return
  if u.hostname!='orbit.test':self.send_error(403);return
  if u.path=='/page':
   self.reply(b'''<body>ORBIT_TEST<script>location.href='http://orbit.test/result?'+encodeURIComponent([navigator.language,Intl.DateTimeFormat().resolvedOptions().timeZone,new Date().getTimezoneOffset()].join(','))</script>''')
  else:
   if u.path=='/result': self.server.results.append(urllib.parse.unquote(u.query))
   self.reply(b'ORBIT_TEST '+self.server.tag)
def server(tag):
 s=http.server.ThreadingHTTPServer(('127.0.0.1',0),Handler);s.tag=tag;s.results=[];threading.Thread(target=s.serve_forever,daemon=True).start();return s
def request(port,raw):
 with socket.create_connection(('127.0.0.1',port),timeout=5) as c:
  c.sendall(raw);f=c.makefile('rb');status=f.readline()
  while f.readline().strip():pass
  if raw.startswith(b'CONNECT') and b'200' in status:
   c.sendall(b'ping');return f.read(5)
  try:return f.read() if b'200' in status else status.strip()
  except ConnectionResetError:return b'reset'
def cmd(p,s):
 p.stdin.write(s+'\n');p.stdin.flush();return p.stdout.readline().strip()
lock=threading.Lock()
def check(name,x):
 with lock:print('PASS' if x else 'FAIL',name)
def tunnel(port):
 c=socket.create_connection(('127.0.0.1',port),timeout=5)
 c.sendall(b'CONNECT orbit.test:443 HTTP/1.1\r\nHost: orbit.test\r\n\r\n')
 f=c.makefile('rb')
 assert b'200' in f.readline()
 while f.readline().strip():pass
 return c,f
A=server(b'A');B=server(b'B')
get=b'GET http://orbit.test/get HTTP/1.1\r\nHost: orbit.test\r\n\r\n'
def protocol_test(p,port):
 import socketserver
 class Fixture(socketserver.StreamRequestHandler):
  def handle(self):
   self.connection.settimeout(3)
   assert self.rfile.read(4)==b'\5\2\0\2'
   self.wfile.write(b'\5\2')
   assert self.rfile.read(1)==b'\1'
   assert self.rfile.read(self.rfile.read(1)[0])==b'example'
   assert self.rfile.read(self.rfile.read(1)[0])==b'dummy-test'
   if self.server.refuse:self.wfile.write(b'\1\1');return
   self.wfile.write(b'\1\0')
   assert self.rfile.read(4)==b'\5\1\0\3'
   assert self.rfile.read(self.rfile.read(1)[0])==b'orbit.test'
   dst=int.from_bytes(self.rfile.read(2),'big')
   self.wfile.write(b'\5\0\0\1\177\0\0\1\0\0')
   if dst==443:self.wfile.write(self.rfile.read(4)+b'S');return
   first=self.rfile.readline();assert first.startswith(b'GET /get ')
   while self.rfile.readline().strip():pass
   self.wfile.write(b'HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok')
 with socketserver.ThreadingTCPServer(('127.0.0.1',0),Fixture) as fake:
  fake.refuse=False;threading.Thread(target=fake.serve_forever,daemon=True).start()
  assert cmd(p,'testproxy '+str(fake.server_address[1]))=='ready'
  check('SOCKS5 HTTP domain',request(port,get)==b'ok')
  raw=b'CONNECT orbit.test:443 HTTP/1.1\r\nHost: orbit.test\r\n\r\n'
  check('SOCKS5 CONNECT',request(port,raw)==b'pingS')
  fake.refuse=True
  check('SOCKS5 rejection',b'502' in request(port,raw))
  fake.shutdown()
def run(args):
 tag,server,browser,num,lang,zone=args
 p=subprocess.Popen(['probe.exe',str(server.server_port),browser,str(num)],stdin=subprocess.PIPE,stdout=subprocess.PIPE,text=True)
 try:
  port=int(p.stdout.readline())
  check(tag+' Node timezone',cmd(p,'node')==zone)
  check(tag+' HTTP' ,request(port,get)==b'ORBIT_TEST '+server.tag)
  check(tag+' CONNECT',request(port,b'CONNECT orbit.test:443 HTTP/1.1\r\nHost: orbit.test\r\n\r\n')==b'ping'+server.tag)
  with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
   flags='--headless=new --disable-background-networking --disable-component-update --disable-sync --disable-extensions --disable-gpu --dump-dom'
   result=cmd(p,'app '+flags+' --user-data-dir="'+profile+'" --proxy-server=http://127.0.0.1:'+str(port)+' --no-first-run --no-default-browser-check --new-window --accept-lang='+lang+' --lang='+lang+' http://orbit.test/page')
   if tag=="Edge":__import__("time").sleep(2)
   print(tag,lang,zone,server.results)
   check(tag+' real browser route',len(server.results)>0 and all(r.startswith(lang+',') for r in server.results))
   check(tag+' locale',any(r.startswith(lang+',') for r in server.results))
   check(tag+' zone',any(zone in r for r in server.results))
  if tag=='Chrome' and 'EDGEONLY' not in os.environ:
   raw=b'POST http://orbit.test/save HTTP/1.1\r\nHost: orbit.test\r\nContent-Length: 7\r\n\r\npayload'
   check('HTTP POST',request(port,raw)==b'payload')
   check('chunked POST',request(port,raw.split(b'Content-Length')[0]+b'Transfer-Encoding: chunked\r\n\r\n3\r\npay\r\n4\r\nload\r\n0\r\n\r\n')==b'payload')
   blob=bytes(range(256))*512
   check('128KiB upload',request(port,raw.split(b'Content-Length')[0]+b'Content-Length: 131072\r\n\r\n'+blob)==blob)
   check('external PAC path',request(port,get.replace(b'/get',b'/proxy.pac'))==b'ORBIT_TEST A')
   check('origin form',request(port,get.replace(b'http://orbit.test',b''))==b'ORBIT_TEST A')
   with socket.create_connection(('127.0.0.1',port),timeout=4) as c:
    c.sendall(raw[:-7].replace(b'Host:',b'Expect: 100-continue\r\nHost:'))
    f=c.makefile('rb');status=f.readline();f.readline();c.sendall(b'payload')
    check('100 Continue',b'100 Continue' in status and f.read().endswith(b'payload'))
   check('stream with pause',request(port,get.replace(b'/get',b'/slow'))==b'startend')
   with concurrent.futures.ThreadPoolExecutor(8) as pool:
    outcomes=list(pool.map(lambda i:request(port,get),range(40)))
    check('40 requests / 8 workers',outcomes==[b'ORBIT_TEST A']*40)
   c,f=tunnel(port)
   c.sendall(b'half');c.shutdown(socket.SHUT_WR)
   check('half close permits response',f.read(5)==b'halfA');f.close();c.close()
   c,f=tunnel(port);c.sendall(b'hold');assert f.read(5)==b'holdA'
   check('current route has evidence',cmd(p,'reply')=='data')
   cmd(p,str(B.server_port))
   check('switch clears evidence',cmd(p,'reply')=='empty')
   c.sendall(b'late')
   check('existing TCP stays on A',f.read(5)==b'lateA');c.close();f.close()
   check('old reply excluded',cmd(p,'reply')=='empty')
   check('switch A to B',request(port,get)==b'ORBIT_TEST B')
   check('new reply registered',cmd(p,'reply')=='data')
   class V6(http.server.ThreadingHTTPServer):address_family=socket.AF_INET6
   v6=V6(('::1',0),Handler);v6.tag=b'V6'
   threading.Thread(target=v6.serve_forever,daemon=True).start()
   cmd(p,'v6 '+str(v6.server_port))
   check('IPv6 upstream literal',request(port,get)==b'ORBIT_TEST V6')
   v6.shutdown();v6.server_close()
   with socket.socket() as q:
    q.bind(('127.0.0.1',0));cmd(p,str(q.getsockname()[1]))
    check('offline 502',b'502' in request(port,get))
   cmd(p,str(A.server_port));check('restore A',request(port,get)==b'ORBIT_TEST A')
   protocol_test(p,port);cmd(p,str(A.server_port))
   check('tracked process only',cmd(p,'guard')=='guard ok' and p.stdout.readline().strip()=='guard finished')
  server.finished=threading.Event();server.entered=threading.Event()
  with socket.create_connection(('127.0.0.1',port),timeout=4) as waiting:
   waiting.sendall(get.replace(b'/get',b'/wait'))
   assert server.entered.wait(3)
   cmd(p,'stop')
   check(tag+' pending upstream closed',server.finished.wait(3))
  with socket.socket() as q:check(tag+' listener stopped',q.connect_ex(('127.0.0.1',port))!=0)
 finally:p.stdin.close();p.wait(timeout=12)
with concurrent.futures.ThreadPoolExecutor(2) as pool:
 list(pool.map(run,[('Chrome',A,r'C:\Program Files\Google\Chrome\Application\chrome.exe',6,'ja-JP','Asia/Tokyo'),('Edge',B,r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',1,'en-US','America/New_York')]))






