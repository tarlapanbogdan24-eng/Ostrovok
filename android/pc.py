# Игрушечный «компьютер» для проверки приложения: отвечает так же, как Островок
import http.server
import json

TOKEN = 'abcdefghjkm'
log = open('android/out/pc.log', 'w', buffering=1)


class H(http.server.BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'

    def log_message(self, *a):
        pass

    def say(self, o, code=200):
        b = json.dumps(o).encode()
        self.send_response(code)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(b)))
        self.end_headers()
        self.wfile.write(b)

    def do_GET(self):
        if '/state' not in self.path:
            log.write('GET %s host=%s origin=%s\n' % (self.path, self.headers['Host'], self.headers['Origin']))
        if self.path == '/hello':
            return self.say(dict(app='ostrovok', pc='TEST-PC', pin=2, closed=False))
        if self.path == f'/{TOKEN}/state':
            return self.say(dict(title='Jingle Bells', artist='Test', playing=True, pos=30, dur=120, vol=40, line='', cover=0, power=True, cpu=12, pc='TEST-PC'))
        if self.path == f'/{TOKEN}/keys':
            return self.say([dict(n='', t='text', v='COPYKEY', c=1, h=False)])
        if self.path == f'/{TOKEN}/files':
            return self.say([dict(id='0123456789ab', name='Привет.txt', size=12, type='text/plain')])
        if self.path == f'/{TOKEN}/get/0123456789ab':
            b = 'FILETEXT1234'.encode()
            self.send_response(200)
            self.send_header('Content-Length', str(len(b)))
            self.end_headers()
            self.wfile.write(b)
            return
        self.say({}, 401)

    def do_POST(self):
        b = self.rfile.read(int(self.headers['Content-Length'] or 0))
        log.write('POST %s %s host=%s origin=%s\n' % (self.path, b[:200].decode('utf8', 'replace'), self.headers['Host'], self.headers['Origin']))
        if self.path == '/pin':
            ok = json.loads(b)['pin'] == '42'
            return self.say(dict(token=TOKEN if ok else None, left=4, closed=False))
        self.say(dict(m=None))


http.server.ThreadingHTTPServer(('0.0.0.0', 47620), H).serve_forever()
