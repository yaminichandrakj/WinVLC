"""Turns VLC's own `vlc --ignore-config --advanced --help-verbose -H` output into Assets/vlc-options.json."""
import json, re, sys
HEAD = re.compile(r'^\s{2,6}(?:-\w, )?--([\w-]+)(?:, --no-[\w-]+)?(?:=?([<{\[].*?[>}\]]))?(?:\s+(.*)|\s*)$')
SKIP = re.compile(r'^(qt-|skins2|key-|global-key|one-instance|started-from-file|playlist-enqueue|help|full-help|longhelp|help-verbose|list|module|advanced|version|config|reset-|intf$|dummy-quiet|gestures-|netsync-|ntservice-|option$|rc-|skinned-|extraintf|control$|color|dbus)')
module = section = ''; out = []; cur = None; blank = True
for line in open(sys.argv[1], encoding='utf-8-sig', errors='replace').read().splitlines():
    if not line.strip(): cur = None; blank = True; continue
    first, blank = blank, False
    m = HEAD.match(line)
    if m:
        name, kind, label = m.groups()
        kind = kind or ''
        cur = dict(name=name, module=module, section=section, label=[label or ''], text=[], type='text', choices=[], default=None)
        if '--no-' + name in line: cur['type'] = 'bool'
        elif kind.startswith('{'): cur['type'] = 'choice'; cur['choices'] = [c.split(' ')[0] for c in kind.strip('{}').split(',')]
        elif 'integer' in kind: cur['type'] = 'integer'
        elif 'float' in kind: cur['type'] = 'float'
        r = re.search(r'\[(-?[\d.]+) \.\. (-?[\d.]+)\]', kind)
        if r: cur['min'], cur['max'] = map(float, r.groups())
        out.append(cur); continue
    indent = len(line) - len(line.lstrip())
    if indent == 1 and not first: cur = None
    elif indent == 1: module = line.strip() if len(line) < 75 and not line.strip().endswith('.') and not line.startswith(' These options') else 'VLC core'; section = ''; cur = None
    elif indent in (2, 3) and line.rstrip().endswith(':'): section = line.strip(' :'); cur = None
    elif cur and indent >= 25: cur['label'].append(line.strip())
    elif cur: cur['text'].append(line.strip())
seen, final = set(), []
for o in out:
    if o['name'] in seen or SKIP.match(o['name']): continue
    seen.add(o['name'])
    label = ' '.join(x for x in o['label'] if x)
    d = re.search(r'\(default (enabled|disabled)\)', label)
    if d: o['default'] = 'true' if d[1] == 'enabled' else 'false'
    o['label'] = re.sub(r'\s*\(default \w+\)', '', label) or o['name']
    o['text'] = ' '.join(o['text'])
    if not o['module'].endswith(')'): o['module'] = 'VLC core'
    if o['module'] == 'VLC core' and o['section']: o['module'] = o['section']
    final.append({k: v for k, v in o.items() if v not in (None, [], '')})
json.dump(final, open(sys.argv[2], 'w', encoding='utf-8'), ensure_ascii=False, separators=(',', ':'))
import collections
print('modules', collections.Counter(o.get('module','?') for o in final).most_common(6), 'longest', max((o.get('module','') for o in final), key=len))
print('raw', len(out), 'kept', len(final), {t: sum(o['type'] == t for o in final) for t in ('bool', 'choice', 'integer', 'float', 'text')})
