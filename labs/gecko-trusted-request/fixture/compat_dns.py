"""Closed lab DNS: never forwards and prints no queried names."""
import socket
sock=socket.socket(socket.AF_INET,socket.SOCK_DGRAM)
sock.bind(("127.0.0.1",53))
while True:
    req, peer=sock.recvfrom(4096)
    if len(req)<17: continue
    i=12; names=[]
    while i<len(req) and req[i]:
        n=req[i]
        if n>63 or i+1+n >= len(req): break
        names.append(req[i+1:i+1+n].lower()); i+=n+1
    if i+5>len(req): continue
    if names==[b"missing-name",b"invalid"]:
        print("CONTROLLED_NXDOMAIN",flush=True)
    sock.sendto(req[:2]+b"\x81\x83\x00\x01\x00\x00\x00\x00\x00\x00"+req[12:i+5],peer)
