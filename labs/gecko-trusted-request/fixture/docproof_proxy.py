from pathlib import Path
p=Path("public_tls_proxy.py")
exec(compile(p.read_text(),str(p),"exec"),{"__name__":"__main__"})
