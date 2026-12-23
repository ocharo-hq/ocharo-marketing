"""Build one standalone app from its revisioned published export."""
import hashlib, html, io, json, os, re, shutil, ssl, sys, urllib.parse, urllib.request, zipfile
from html.parser import HTMLParser
from pathlib import Path


class Links(HTMLParser):
    """Collects every address a page loads or links to."""
    def __init__(self, text):
        super().__init__(); self.urls=[]; self.feed(text)

    def handle_starttag(self, tag, attrs):
        for name, value in attrs:
            if name in ('href','src','action') and value: self.urls.append(value)
            if name=='srcset' and value: self.urls.extend(part.split()[0] for part in value.split(',') if part.strip())


def is_held(path):
    """Tells whether the artifact answers a root-relative path."""
    file=staging/urllib.parse.unquote(path).lstrip('/')
    return (file/'index.html').is_file() if path.endswith('/') else file.is_file() or (file/'index.html').is_file()


def owner(path):
    """Names the publication a path belongs to; none for a path only a missing file could answer."""
    if is_held(path) and (path!='/' or app=='blog'): return app
    first=path.split('/')[1]
    if first in ('atlas','wear','catalogue'): return first
    return 'blog' if first in ('','journal','topics','uz','ru','feed.xml') else None


def rehome(text):
    """Points the live site's addresses and the links to sibling publications at the hosts they are published on."""
    def absolute(match):
        path=match['path'] or '/'; key=owner(urllib.parse.urlsplit(path).path)
        return (origins.get(key) or base)+(match['path'] or '')
    def relative(match):
        path=urllib.parse.urlsplit(match['url']).path; key=owner(path)
        origin=None if key in (app,None) else origins[key] or (base if base.startswith('https://') else None)
        return f'{match["name"]}="{origin or ""}{match["url"]}"'
    if base: text=re.sub(re.escape(base)+r'(?P<path>/[^"<\s\\]*)?(?=["<\s\\]|$)',absolute,text)
    return re.sub(r'(?P<name>\b(?:href|src|action))="(?P<url>/(?!/)[^"]*)"',relative,text)


def unresolved_links():
    """Lists each address of the artifact's own host that no file of the artifact answers."""
    found=[]
    for page in sorted(staging.rglob('*.html')):
        here='/'+page.relative_to(staging).as_posix()
        for url in Links(page.read_text(encoding='utf-8')).urls:
            own=url[len(origins[app]):] or '/' if origins[app] and url.startswith(origins[app]) else url
            if urllib.parse.urlsplit(own).scheme or own.startswith(('//','#')): continue
            path=urllib.parse.urlsplit(urllib.parse.urljoin(here,own)).path
            if owner(path)!=app: found.append(f'{here} -> {url}')
    return sorted(set(found))


version=os.environ.get('APP_VERSION','dev')
if version=='0.0.0': version='dev'
app=sys.argv[1]
if app not in ('atlas','wear','blog','catalogue'): raise SystemExit('Unknown publication')
root=Path(__file__).resolve().parents[1]; target=root/'apps'/app/'dist'
archive=os.environ.get('OCHARO_EXPORT_ARCHIVE')
locale=os.environ.get('OCHARO_CATALOGUE_LOCALE') if app=='catalogue' else None
if archive: data=Path(archive).read_bytes()
else:
    # A live fetch reads Editorial's export as the public-build client, with a token bound to that one Editorial.
    secret=os.environ.get('OCHARO_EXPORT_CLIENT_SECRET')
    if not secret: raise SystemExit('Published export unavailable. Set OCHARO_EXPORT_ARCHIVE, or OCHARO_EXPORT_CLIENT_SECRET for a live export.')
    origin=os.environ.get('OCHARO_EDITORIAL_URL','https://localhost:8280').rstrip('/')
    authority=os.environ.get('OCHARO_IDENTITY_URL','https://localhost:8404').rstrip('/')
    if not origin.startswith('https://') or not authority.startswith('https://'): raise SystemExit('Use HTTPS Editorial and Identity origins')
    endpoint='/api/blog/export/site.zip' if app=='blog' else '/api/blog/export/'+app+'.zip'
    if locale: endpoint+='?'+urllib.parse.urlencode({'locale':locale})
    context=ssl.create_default_context(cafile=os.environ.get('OCHARO_CA_FILE'))
    form=urllib.parse.urlencode({'grant_type':'client_credentials','client_id':os.environ.get('OCHARO_EXPORT_CLIENT_ID','public-build'),'client_secret':secret,'resource':origin+'/'}).encode()
    try:
        with urllib.request.urlopen(urllib.request.Request(authority+'/connect/token',data=form),context=context,timeout=30) as response: token=json.load(response)['access_token']
        with urllib.request.urlopen(urllib.request.Request(origin+endpoint,headers={'Authorization':'Bearer '+token}),context=context,timeout=60) as response: data=response.read()
    except Exception as e: raise SystemExit('Published export unavailable. Start Editorial and Identity, or set OCHARO_EXPORT_ARCHIVE. '+str(e))
with zipfile.ZipFile(io.BytesIO(data)) as bundle:
    if app != 'blog' and ('publication.json' not in bundle.namelist() or json.loads(bundle.read('publication.json')).get('publication') != app): raise SystemExit('Export belongs to another publication')
    if app=='catalogue' and locale and json.loads(bundle.read('publication.json')).get('locale')!=locale: raise SystemExit('Catalogue export language does not match the requested language')
    if app == 'blog' and ('site.css' not in bundle.namelist() or 'feed.xml' not in bundle.namelist()): raise SystemExit('Choose the Blog published export')
    if 'index.html' not in bundle.namelist(): raise SystemExit('Export has no home page')
    if any(p.startswith('/') or '..' in Path(p).parts for p in bundle.namelist()): raise SystemExit('Unsafe export path')
    staging=target.with_name('dist-building'); shutil.rmtree(staging,ignore_errors=True); staging.mkdir(parents=True)
    bundle.extractall(staging)
# Optional public origins let every artifact deploy on its own host without merging visual identity.
origins={key:os.environ.get('OCHARO_PUBLIC_'+key.upper()+'_URL','').rstrip('/') for key in ('atlas','wear','blog','catalogue')}
if any(origin and not origin.startswith('https://') for origin in origins.values()): raise SystemExit('Public origins must use HTTPS')
manifest=staging/'publication.json'
base=((json.loads(manifest.read_text(encoding='utf-8')).get('baseUrl') if manifest.is_file() else None) or '').rstrip('/')
for file in [*staging.rglob('*.html'),*staging.rglob('*.xml'),*staging.glob('robots.txt')]:
    text=file.read_text(encoding='utf-8')
    if file.suffix=='.html': text=re.sub(r'(<small[^>]*data-app-version[^>]*>)[^<]*(</small>)', lambda m: re.sub(r'title="[^"]*"', 'title="'+html.escape(version, quote=True)+'"', m[1])+html.escape(version)+m[2], text)
    # A static host answers no enquiry, so the link to the live form keeps the live site's address.
    parts=re.split(r'(<a\b[^>]*\bdata-live-enquiry\b[^>]*>)',text)
    file.write_text(''.join(part if index%2 else rehome(part) for index,part in enumerate(parts)),encoding='utf-8')
unresolved=unresolved_links()
if unresolved:
    print('Links no page of the artifact answers:\n  '+'\n  '.join(unresolved),file=sys.stderr)
    if os.environ.get('OCHARO_ALLOW_UNRESOLVED_LINKS')!='1':
        shutil.rmtree(staging)
        raise SystemExit('Set OCHARO_PUBLIC_{ATLAS,WEAR,BLOG,CATALOGUE}_URL to the published hosts, or OCHARO_ALLOW_UNRESOLVED_LINKS=1 to keep the dead links.')
(staging/'build-manifest.json').write_text(json.dumps({'publication':app,'version':version,'source':'published-revisions','exportSha256':hashlib.sha256(data).hexdigest()},indent=2)+'\n')
shutil.rmtree(target,ignore_errors=True); staging.rename(target)
print(json.dumps({'publication':app,'pages':len(list(target.rglob('*.html'))),'artifact':str(target),'source':'published-revisions','unresolvedLinks':len(unresolved)}))
