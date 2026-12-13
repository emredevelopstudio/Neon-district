import re, sys, urllib.request, urllib.parse, html
q = sys.argv[1]; pages = int(sys.argv[2]) if len(sys.argv) > 2 else 1
for p in range(1, pages + 1):
    url = "https://freesound.org/search/?" + urllib.parse.urlencode({"q": q, "f": 'license:"Creative Commons 0"', "s": "Downloads (most first)", "page": p})
    req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
    t = urllib.request.urlopen(req, timeout=30).read().decode("utf-8", "replace")
    blocks = t.split('data-sound-id="')[1:]
    for b in blocks:
        sid = b.split('"', 1)[0]
        title = re.search(r'title="([^"]*)">', b)
        lic = re.search(r'title="License: ([^"]*)"', b)
        dur = re.search(r'(\d+:\d\d(?:\.\d+)?)', b)
        ogg = re.search(r'data-ogg="([^"]+)"', b)
        user = re.search(r'/people/([^/]+)/sounds/', b)
        print(sid, "|", user.group(1) if user else "?", "|", html.unescape(title.group(1)) if title else "?", "|",
              lic.group(1) if lic else "?", "|", dur.group(1) if dur else "?", "|", ogg.group(1).replace("-lq.", "-hq.") if ogg else "")
