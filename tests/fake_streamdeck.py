# Runs the built plugin against a made-up Stream Deck (own port) and a made-up host program (own names in memory).
# Reads the real Afterburner if it is running, never switches a profile: the plugin gets "-dry", or has no setup.
#   python tests/fake_streamdeck.py [folder for pictures]
import base64, ctypes, hashlib, json, mmap, os, socket, struct, subprocess, sys, threading, time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
EXE = os.path.join(ROOT, 'build', 'de.hendrik4k.gpuprofile.sdPlugin', 'gpu-profile-switch.exe')
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, 'build', 'fake')
ACTION = 'de.hendrik4k.gpuprofile.switch'
os.makedirs(OUT, exist_ok=True)
k32 = ctypes.WinDLL('kernel32'); H = ctypes.c_void_p
for f in ('CreateEventW', 'OpenEventW'): getattr(k32, f).restype = H
bad = 0


def check(ok, what):
    global bad
    bad += not ok
    print(('  [ok]   ' if ok else '  [FAIL] ') + what)


class Deck:
    def __init__(self, host, *extra, lang='en'):
        s = socket.socket(); s.bind(('127.0.0.1', 0)); s.listen(1)
        self.p = subprocess.Popen([EXE, '-port', str(s.getsockname()[1]), '-pluginUUID', 'TEST', '-registerEvent', 'registerPlugin',
                                   '-info', json.dumps({'application': {'language': lang}}), '-host', host, *extra])
        self.c, _ = s.accept(); h = b''
        while b'\r\n\r\n' not in h: h += self.c.recv(4096)
        key = [l.split(b': ')[1] for l in h.split(b'\r\n') if l.lower().startswith(b'sec-websocket-key')][0]
        self.c.sendall(b'HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: '
                       + base64.b64encode(hashlib.sha1(key + b'258EAFA5-E914-47DA-95CA-C5AB0DC85B11').digest()) + b'\r\n\r\n')
        self.msgs = []; threading.Thread(target=self.read, daemon=True).start(); time.sleep(.6)

    def exact(self, n):
        b = b''
        while len(b) < n:
            x = self.c.recv(n - len(b))
            if not x: raise EOFError
            b += x
        return b

    def read(self):
        buf = b''
        try:
            while True:
                a, l = self.exact(2); m = l & 128; l &= 127
                if l == 126: l = struct.unpack('>H', self.exact(2))[0]
                elif l == 127: l = struct.unpack('>Q', self.exact(8))[0]
                k = self.exact(4) if m else b'\0' * 4; d = bytes(x ^ k[i % 4] for i, x in enumerate(self.exact(l)))
                if a & 15 in (0, 1):
                    buf += d
                    if a & 128: self.msgs.append((time.time(), json.loads(buf))); buf = b''
        except Exception: pass

    def send(self, ev, **payload):
        d = json.dumps({'event': ev, 'action': ACTION, 'context': 'C1', 'device': 'D', 'payload': payload}).encode()
        self.c.sendall(b'\x81' + (bytes([len(d)]) if len(d) < 126 else b'\x7e' + struct.pack('>H', len(d))) + d)

    def pics(self, since):
        if self.p.poll() not in (None, 0): sys.exit('the plugin has crashed')
        return [m for m in self.msgs if m[0] >= since and m[1]['event'] == 'setImage']

    def save(self, name, i=-1):
        p = self.pics(0)
        if p: open(os.path.join(OUT, name + '.png'), 'wb').write(base64.b64decode(p[i][1]['payload']['image'].split(',')[1]))

    def cpu(self):
        t = [ctypes.c_ulonglong() for _ in range(4)]
        k32.GetProcessTimes(H(int(self.p._handle)), *[ctypes.byref(x) for x in t]); return (t[2].value + t[3].value) / 1e4

    def close(self): self.c.shutdown(2); self.c.close(); return self.p.wait(5)


class Host:
    def __init__(self, name):
        self.map = mmap.mmap(-1, 512, tagname=name); self.slot = mmap.mmap(-1, 16, tagname=name + '.Slot')
        self.req = k32.CreateEventW(None, False, False, name + '.Request'); self.chg = k32.CreateEventW(None, False, False, name + '.Changed')
        self.seq = 0; self.s = dict(active=3, used=15, boost=1, mhz=1815.0, volt=.825, blocked='', error=''); self.asked = []
        self.live = True; self.lock = threading.Lock(); self.apply = True; self.write()
        self.t = threading.Thread(target=self.run); self.t.start()

    def write(self, **kv):
        with self.lock:
            self.s.update(kv); s = self.s; m = self.map
            m[4:8] = struct.pack('<i', self.seq + 1)
            m[16:28] = struct.pack('<iii', s['active'], s['used'], s['boost']); m[32:48] = struct.pack('<dd', s['mhz'], s['volt'])
            for o, t in ((48, s['blocked']), (256, s['error'])):
                b = t.encode('utf-16-le'); m[o:o + 4 + len(b)] = struct.pack('<i', len(b)) + b
            m[8:16] = struct.pack('<q', int((time.time() + 62135596800) * 1e7)); m[0:4] = b'GPSH'
            self.seq += 2; m[4:8] = struct.pack('<i', self.seq)
        if kv: k32.SetEvent(H(self.chg))

    def run(self):
        last = 0
        while self.live:
            if k32.WaitForSingleObject(H(self.req), 100) == 0:
                n = struct.unpack('<i', self.slot[0:4])[0]; self.slot[0:4] = b'\0' * 4; self.asked.append((time.time(), n))
                if self.apply: time.sleep(.4); self.write(active=n)
            if time.time() - last > 1: last = time.time(); self.write()

    def close(self):
        self.live = False; self.t.join(); self.map.close(); self.slot.close()
        for e in (self.req, self.chg): k32.CloseHandle(H(e))


name = r'Local\GpuProfileSwitchFake.%d' % os.getpid()
print('On its own, not set up (real readings, nothing can be switched)')
d = Deck(name + 'a', lang='de'); check(d.msgs[0][1] == {'event': 'registerPlugin', 'uuid': 'TEST'}, 'registers')
t = time.time(); d.send('willAppear', settings={'boost': '1'}); time.sleep(2); check(len(d.pics(t)) > 0, 'first picture after %.0f ms' % ((d.pics(t)[0][0] - t) * 1000)); d.save('1-own')
z = d.cpu(); t = time.time(); time.sleep(12); print('         at rest, 12 s: %d pictures, %.0f ms CPU' % (len(d.pics(t)), d.cpu() - z))
t = time.time(); d.send('keyDown'); time.sleep(1); d.save('2-not-set-up'); time.sleep(6); check(0 < len(d.pics(t)) < 12, 'press: only the hint, no ring (%d pictures in 7 s)' % len(d.pics(t)))
t = time.time(); d.send('propertyInspectorDidAppear'); time.sleep(1.5); r = [m[1]['payload'] for m in d.msgs if m[1]['event'] == 'sendToPropertyInspector']; print('         settings page gets', r[-1] if r else None); check(bool(r) and not r[-1]['ready'], 'settings page: status arrives, not set up')
check(d.close() == 0, 'ends together with the Stream Deck')

print('On its own, dry run (the switch command is left out)')
d = Deck(name + 'b', '-dry'); d.send('willAppear', settings={}); time.sleep(1.5)
z = d.cpu(); t = time.time(); d.send('keyDown'); time.sleep(1.5); n = len(d.pics(t)); f = d.pics(t); c = d.cpu() - z; d.save('3-half'); time.sleep(9.2)
print('         ring: first picture after %.0f ms, %d pictures in 1.5 s, %.0f ms CPU' % ((f[0][0] - t) * 1000 if f else -1, n, c)); check(10 <= n <= 20, 'about ten pictures per second')
time.sleep(.5); d.save('4-not-switched'); time.sleep(3.5); t = time.time(); d.save('5-after'); time.sleep(3); check(len(d.pics(t)) <= 5, 'afterwards at rest again (%d pictures in 3 s)' % len(d.pics(t))); d.close()

print('Clock in percent')
d = Deck(name + 'p', '-dry'); d.send('willAppear', settings={'percent': True, 'original': '1770'}); time.sleep(1.5); d.save('12-percent')
t = time.time(); d.send('didReceiveSettings', settings={'percent': True, 'original': ''}); time.sleep(1); check(len(d.pics(t)) > 0, 'no original clock: changes to MHz'); d.save('13-no-original'); d.close()

print('With a host program')
h = Host(name + 'c'); d = Deck(name + 'c'); d.send('willAppear', settings={'seconds': 2}); time.sleep(2.5); d.save('6-host')
t = time.time(); d.send('keyDown'); time.sleep(4)
check([n for _, n in h.asked] == [4] and 1.95 < h.asked[0][0] - t < 2.4, 'one press: exactly one request, P%s after %.2f s' % (h.asked[0][1], h.asked[0][0] - t)); d.save('7-host-done')
h.asked.clear(); d.send('keyDown'); time.sleep(.3); d.send('keyDown'); time.sleep(.3); d.send('keyDown'); time.sleep(4.5); check([n for _, n in h.asked] == [3], 'three quick presses from P4: only P3')
h.asked.clear(); t = time.time(); d.send('keyDown'); time.sleep(.8); d.send('keyDown'); t2 = time.time(); time.sleep(.47); a = len(d.pics(0)); time.sleep(.28); b = len(d.pics(0)); time.sleep(2.9)   # the arrow has arrived, the ring turns round
check(b > a and [n for _, n in h.asked] == [1] and 1.95 < h.asked[0][0] - t2 < 2.4, 'pressed again after 0.8 s: ring moves, one request %.2f s after the last press' % (h.asked[0][0] - t2)); h.write(active=3); time.sleep(1)
h.asked.clear(); [(d.send('keyDown'), time.sleep(.5)) for _ in range(4)]; time.sleep(4); check(h.asked == [] and h.s['active'] == 3, 'once around: no request')
d.send('keyDown'); time.sleep(1.8); d.send('keyDown'); time.sleep(4); check([n for _, n in h.asked] == [1], 'press just before full: only the new pick, P1'); d.save('8-boost')
h.asked.clear(); d.send('keyDown'); time.sleep(1); h.write(active=4); time.sleep(4); check(h.asked == [], 'changed from outside while the ring fills: no request')
d.send('keyDown'); time.sleep(1); d.send('willDisappear'); time.sleep(3); t = time.time(); time.sleep(2); check(h.asked == [] and not d.pics(t), 'key gone while the ring fills: no request, no picture')
d.send('willAppear', settings={'seconds': 2}); time.sleep(2); d.send('keyDown'); time.sleep(1); h.write(blocked='In use'); time.sleep(.5); d.save('9-blocked'); time.sleep(3); check(h.asked == [], 'blocked while the ring fills: no request'); h.write(blocked='')
h.apply = False; d.send('keyDown'); time.sleep(3); h.write(error='No reply'); time.sleep(.4); d.save('10-error'); check([n for _, n in h.asked] == [1], 'host reports an error: shown, one request only'); h.write(error='')
time.sleep(3); z = d.cpu(); t = time.time(); time.sleep(12); check(len(d.pics(t)) == 0, 'at rest, 12 s: %d pictures, %.0f ms CPU' % (len(d.pics(t)), d.cpu() - z))
h.write(mhz=210.0); time.sleep(.5); check(len(d.pics(t)) == 1, 'live values: a new reading is a new picture')
h.apply = True; h.write(active=3); time.sleep(.5); d.send('keyDown'); time.sleep(1.5); t = time.time(); h.write(mhz=1500.0); time.sleep(.3); d.save('14-selected'); time.sleep(3); d.save('15-applied'); check(h.s['active'] == 4, 'preview, then applied')
for sec in (4, 3):   # what the slider in the settings sends; 3 is the standard without a setting
    h.write(active=3); time.sleep(1); d.send('didReceiveSettings', settings={'seconds': sec} if sec != 3 else {}); time.sleep(.5); h.asked.clear(); t = time.time(); d.send('keyDown'); time.sleep(sec + 1.5)
    check(len(h.asked) == 1 and sec - .05 < h.asked[0][0] - t < sec + .4, 'ring time %d s: one request after %.2f s' % (sec, h.asked[0][0] - t if h.asked else -1))
h.write(active=3, mhz=210.0); d.send('didReceiveSettings', settings={'values': 'max'}); time.sleep(1.5); a = d.pics(0)[-1][1]['payload']['image']; d.save('16-maximum'); t = time.time()
for x in (225.0, 1500.0, 210.0): h.write(mhz=x); time.sleep(.6)
check(len(d.pics(t)) == 0, 'saved maximum: a new reading changes nothing')
t = time.time(); h.write(active=0, mhz=1700.0); time.sleep(1); d.save('17-no-profile'); n = len(d.pics(t)); h.write(mhz=1715.0); time.sleep(.6); check(n > 0 and len(d.pics(t)) == n + 1, 'saved maximum, but no matching profile: live readings')
h.write(active=3, mhz=210.0); time.sleep(1); check(d.pics(0)[-1][1]['payload']['image'] == a, 'profile found again: the same maximum'); d.send('didReceiveSettings', settings={'values': 'live'}); time.sleep(1); check(d.pics(0)[-1][1]['payload']['image'] != a, 'back to live readings')
names = {'seconds': 1, 'name4': 'Quiet', 'name3': 'A name that is far too long'}
h.write(active=3, mhz=210.0); d.send('didReceiveSettings', settings=names); time.sleep(1); h.asked.clear(); d.send('keyDown'); time.sleep(1.2)
while h.s['active'] != 4 and time.time() - t < 30: time.sleep(.01)
t = time.time(); time.sleep(1.6); n = len(d.pics(t)); d.save('18-name'); t2 = time.time(); time.sleep(.5); still = len(d.pics(t2)) == 0; time.sleep(2.2); d.save('19-values-again'); check(5 <= n <= 14 and still and len(d.pics(t2)) >= 5, 'name: turns in, stands still, turns back (%d + %d pictures)' % (n, len(d.pics(t2))))
time.sleep(.6); t = time.time(); time.sleep(3); check(len(d.pics(t)) == 0, 'then at rest again')
d.send('keyDown'); time.sleep(.2); d.send('keyDown'); time.sleep(.2); d.send('keyDown'); time.sleep(2.9); d.save('20-long-name'); check(d.p.poll() is None, 'long name with spaces'); h.asked.clear(); d.send('keyDown'); time.sleep(.6); d.save('21-pressed-during-name'); time.sleep(2); check(len(h.asked) == 1, 'pressed while the name is shown: a normal selection')
time.sleep(3)
h.write(active=3); time.sleep(1); d.send('didReceiveSettings', settings={'seconds': 1, 'name4': 'Quiet', 'order': 'values', 'valuePreview': False}); time.sleep(.5); d.send('keyDown'); t = time.time()
while h.s['active'] != 4 and time.time() - t < 10: time.sleep(.01)
time.sleep(.9); d.save('22-no-value-preview'); t = time.time(); time.sleep(5); check(len(d.pics(t)) == 0, 'value preview off: the values at once and nothing else')
h.write(active=3); time.sleep(1); opt = {'seconds': 1, 'name4': 'Quiet', 'name1': 'Boost', 'choose': 'name'}; image = lambda: d.pics(0)[-1][1]['payload']['image']
d.send('didReceiveSettings', settings=dict(opt, choose='nonsense')); time.sleep(.5); d.send('keyDown'); time.sleep(.7); d.save('25-choosing-clock'); a = image(); time.sleep(5)
h.write(active=3); time.sleep(1); d.send('didReceiveSettings', settings=opt); time.sleep(.5); h.asked.clear(); d.send('keyDown'); time.sleep(.7); d.save('26-choosing-name'); check(image() != a, 'while choosing: name instead of clock, only with the right setting')
t = time.time()
while h.s['active'] != 4 and time.time() - t < 10: time.sleep(.01)
t = time.time(); time.sleep(1.4); d.save('27-clock-alone'); time.sleep(2.1); d.save('27-voltage-alone'); time.sleep(2); d.save('27-both'); n = len(d.pics(t)); a = image(); t = time.time(); time.sleep(2); check(15 <= n <= 32 and len(d.pics(t)) == 0, 'loaded: clock, voltage, both, then at rest (%d pictures)' % n)
h.write(active=3); time.sleep(1); d.send('didReceiveSettings', settings=dict(opt, volt=False)); time.sleep(.5); d.save('27-no-voltage-at-rest'); d.send('keyDown'); t = time.time()
while h.s['active'] != 4 and time.time() - t < 10: time.sleep(.01)
time.sleep(1.3); d.save('27-only-clock'); t = time.time(); time.sleep(4); check(len(d.pics(t)) == 0 and image() != a, 'voltage off: the clock turns in and stays')
h.write(active=3); time.sleep(1); d.send('didReceiveSettings', settings=opt); time.sleep(.5); h.asked.clear(); d.send('keyDown'); t = time.time()
while h.s['active'] != 4 and time.time() - t < 10: time.sleep(.01)
time.sleep(1.2); d.send('keyDown'); time.sleep(.15); d.save('28-pressed-in-between'); time.sleep(.2); d.send('keyDown'); time.sleep(.5); d.save('29-no-name'); time.sleep(6); check([n for _, n in h.asked] == [4, 2], 'pressed on: P2 has no name and shows its clock, one request')
time.sleep(1); t = time.time(); time.sleep(3); check(len(d.pics(t)) == 0, 'and at rest')
h.write(active=3); time.sleep(1); d.send('didReceiveSettings', settings={'seconds': 2, 'slower': 100}); time.sleep(.5); h.asked.clear(); d.send('keyDown'); time.sleep(1.2); d.send('keyDown'); t0 = time.time(); time.sleep(.4); d.save('30-no-return'); time.sleep(3); check(len(h.asked) == 1 and abs(h.asked[0][0] - t0 - 2) < .25, 'no return: one switch, 2 s after the last press')
h.write(active=3); time.sleep(1); d.send('didReceiveSettings', settings={'seconds': 2, 'flow': 60}); time.sleep(.5); h.asked.clear(); d.send('keyDown'); time.sleep(1.2); d.send('keyDown'); t0 = time.time(); time.sleep(.4); d.save('31-goes-on'); time.sleep(3); check(len(h.asked) == 1 and abs(h.asked[0][0] - t0 - 2) < .25, 'goes on forwards: one switch, 2 s after the last press')
h.write(active=3); time.sleep(5); h.asked.clear()
for i in range(4): d.send('keyDown'); time.sleep(.6 if i == 0 else .15)
time.sleep(4); check(h.asked == [], 'no return, back at the active profile: nothing switched'); t = time.time(); time.sleep(3); check(len(d.pics(t)) == 0, 'and at rest')
t = time.time(); h.close(); time.sleep(4); print('         host closed: %d picture(s) in 4 s' % len(d.pics(t))); d.save('11-host-gone'); check(d.close() == 0, 'ends together with the Stream Deck')
print('All good.' if not bad else '%d FAILED' % bad); sys.exit(bad)
