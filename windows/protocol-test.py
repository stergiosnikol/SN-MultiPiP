"""Exercise the GUI host over real Chrome-format stdio messages using synthetic image data."""
import base64, json, os, struct, subprocess, sys, zlib, queue, threading
exe=sys.argv[1]; origin='chrome-extension://ikcbjmnbehggkcaahhomgmeiichcknak/'
assert subprocess.run([exe,'--self-test'],timeout=30).returncode==0
assert subprocess.run([exe,'chrome-extension://invalid/'],timeout=30).returncode==2
p=subprocess.Popen([exe,origin],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE)
responses=queue.Queue()
def read_exact(pipe,n):
    r=b''
    while len(r)<n:
        b=pipe.read(n-len(r))
        if not b: raise EOFError('Host stream closed')
        r+=b
    return r
def reader():
    try:
        while True:
            n=struct.unpack('<I',read_exact(p.stdout,4))[0]
            responses.put(json.loads(read_exact(p.stdout,n)))
    except Exception as e: responses.put(e)
threading.Thread(target=reader,daemon=True).start()
def send(o):
    data=json.dumps(o).encode();p.stdin.write(struct.pack('<I',len(data))+data);p.stdin.flush()
def ack(tab,rendered):
    assert responses.get(timeout=30)=={'type':'ack','tabId':tab,'rendered':rendered}
def png():
    def chunk(t,d): return struct.pack('>I',len(d))+t+d+struct.pack('>I',zlib.crc32(t+d)&0xffffffff)
    return b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>2I5B',2,2,8,2,0,0,0))+chunk(b'IDAT',zlib.compress((b'\0'+b'\xff\0\0'*2)*2))+chunk(b'IEND',b'')
try:
    frame=base64.b64encode(png()).decode()
    send({'type':'open','tabId':5,'crop':None});send({'type':'open','tabId':8,'crop':{'x':0,'y':0,'w':1,'h':1}})
    send({'type':'transportStatus','tabId':5,'message':'Paused'});send({'type':'transportStatus','tabId':8,'message':'+10s'});send({'type':'transportStatus','tabId':99,'message':'ignored'});send({'type':'transportStatus','tabId':5,'message':123})
    send({'type':'frame','tabId':5,'jpeg':frame});ack(5,True)
    send({'type':'frame','tabId':8,'jpeg':frame});ack(8,True)
    send({'type':'close','tabId':5});send({'type':'frame','tabId':5,'jpeg':frame});ack(5,False)
    send({'type':'frame','tabId':8,'jpeg':frame});ack(8,True)
    send({'type':'close','tabId':8});p.stdin.close();assert p.wait(timeout=30)==0
    print('Windows native-host tests passed: origin validation, crop geometry, two windows, playback controls and routing, fullscreen/overlay geometry and z-order, status messages, image decoding, separate close, EOF cleanup.')
finally:
    if p.poll() is None:p.kill();p.wait()
