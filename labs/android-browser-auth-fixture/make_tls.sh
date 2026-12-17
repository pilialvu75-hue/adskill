#!/usr/bin/env bash
# Produce a distinct, short-lived test CA; never change the host/emulator trust store.
set -euo pipefail
umask 077
out=${1:?pass an empty temporary output directory}
mkdir -p -- "$out"
test -z "$(ls -A -- "$out")"
openssl req -x509 -newkey rsa:2048 -nodes -days 1 -sha256 -subj '/CN=ADS Kill ephemeral fixture CA' \
  -addext 'basicConstraints=critical,CA:TRUE,pathlen:0' \
  -addext 'keyUsage=critical,keyCertSign,cRLSign' -keyout "$out/ca.key" -out "$out/ca.pem" 2>/dev/null
openssl req -new -newkey rsa:2048 -nodes -sha256 -subj '/CN=127.0.0.1' \
  -keyout "$out/server.key" -out "$out/server.csr" 2>/dev/null
printf '%s\n' 'subjectAltName=IP:127.0.0.1,DNS:tab-first.localhost,DNS:tab-second.localhost' 'basicConstraints=critical,CA:FALSE' \
  'keyUsage=critical,digitalSignature,keyEncipherment' 'extendedKeyUsage=serverAuth' > "$out/leaf.cnf"
openssl x509 -req -in "$out/server.csr" -CA "$out/ca.pem" -CAkey "$out/ca.key" -CAcreateserial \
  -days 1 -sha256 -extfile "$out/leaf.cnf" -out "$out/server.pem" 2>/dev/null
rm -- "$out/ca.key" "$out/server.csr" "$out/ca.srl" "$out/leaf.cnf"
