"""Cuts, narrates and subtitles the explainer videos filmed by Record-ExplainerVideos.ps1.

Reads storyboards.json and the takes (MKV + markers JSON) in artifacts/explainer-videos/vs/takes,
and writes, per video, in artifacts/explainer-videos/vs/media:
  <id>.mp4             H.264 + AAC English narration + five mov_text subtitle tracks
  <id>.<lang>.vtt      WebVTT subtitles for the website player
  <id>.<lang>.md       transcripts
  <id>.poster.jpg      poster for click-to-play loading
Narration uses the Windows voice Microsoft Zira Desktop (System.Speech), cached by text.

Usage: python -I scripts/ExplainerVideos/compose.py [lnk2019 c1083 lnk2038]
Requires Pillow and imageio-ffmpeg in artifacts/video-tools (pip install --target).
"""
from pathlib import Path
import hashlib
import json
import re
import subprocess
import sys
import wave

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / 'artifacts' / 'video-tools'))
from PIL import Image, ImageDraw, ImageFont  # noqa: E402
import imageio_ffmpeg  # noqa: E402

FFMPEG = imageio_ffmpeg.get_ffmpeg_exe()
ROOT = REPO / 'artifacts' / 'explainer-videos' / 'vs'
TAKES = ROOT / 'takes'
MEDIA = ROOT / 'media'
BUILD = ROOT / 'build'
W, H, FPS = 1600, 900, 30
LANGS = ['en', 'fr', 'de', 'it', 'es']
LANGUAGE_NAMES = {'en': 'English', 'fr': 'Français', 'de': 'Deutsch', 'it': 'Italiano', 'es': 'Español'}
ISO639_2 = {'en': 'eng', 'fr': 'fra', 'de': 'deu', 'it': 'ita', 'es': 'spa'}
# Narration starts this long after its scene, and the scene lasts at least this long after it.
LEAD, TAIL = 0.35, 0.7
FONTS = Path('C:/Windows/Fonts')
BG, INK, MUTED, ACCENT, PANEL = '#0b1220', '#edf3fc', '#a9b9cf', '#59dfbf', '#121e30'


def run(arguments):
    result = subprocess.run(arguments, capture_output=True, text=True, encoding='utf-8', errors='replace')
    if result.returncode != 0:
        raise RuntimeError('Command failed: ' + ' '.join(map(str, arguments[:8])) + '\n' + result.stderr[-3000:])
    return result


def ffmpeg(*arguments):
    return run([FFMPEG, '-hide_banner', '-loglevel', 'error', '-y', *map(str, arguments)])


def wav_seconds(path):
    with wave.open(str(path), 'rb') as audio:
        return audio.getnframes() / audio.getframerate()


# ---------------------------------------------------------------- narration
def synthesize(texts):
    """Speaks each text into a cached WAV file; returns {text: path}."""
    cache = BUILD / 'speech'
    cache.mkdir(parents=True, exist_ok=True)
    paths = {text: cache / (hashlib.sha1(text.encode('utf-8')).hexdigest()[:16] + '.wav') for text in texts}
    missing = [(text, str(path)) for text, path in paths.items() if not path.exists()]
    if missing:
        jobs = BUILD / 'speech-jobs.json'
        jobs.write_text(json.dumps([{'text': t, 'path': p} for t, p in missing]), encoding='utf-8')
        script = (
            "Add-Type -AssemblyName System.Speech; "
            "$jobs = Get-Content -LiteralPath '" + str(jobs) + "' -Raw -Encoding UTF8 | ConvertFrom-Json; "
            "$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; "
            "try { $s.SelectVoice('Microsoft Zira Desktop'); $s.Rate = 0; "
            "foreach ($j in $jobs) { $s.SetOutputToWaveFile($j.path); $s.Speak($j.text); $s.SetOutputToNull() } } "
            "finally { $s.Dispose() }")
        run(['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', script])
    return paths


# ---------------------------------------------------------------- cards
def font(name, size):
    return ImageFont.truetype(str(FONTS / name), size)


def card_image(path, lines):
    """lines: list of (text, font, color, gap_before)."""
    image = Image.new('RGB', (W, H), BG)
    draw = ImageDraw.Draw(image)
    heights = [draw.textbbox((0, 0), text, font=f)[3] for text, f, _, _ in lines]
    total = sum(heights) + sum(gap for _, _, _, gap in lines)
    y = (H - total) / 2
    for (text, f, color, gap), height in zip(lines, heights):
        y += gap
        width = draw.textlength(text, font=f)
        draw.text(((W - width) / 2, y), text, font=f, fill=color)
        y += height
    # Brand mark, as in the illustrated videos.
    draw.rounded_rectangle((64, 56, 92, 84), radius=7, fill=ACCENT)
    draw.text((106, 50), 'CppPilot', font=font('segoeuib.ttf', 30), fill=INK)
    image.save(path)


def card_lines(kind, video, cards):
    if kind == 'intro':
        return [(video['code'], font('segoeuib.ttf', 96), ACCENT, 0),
                (video['title']['en'], font('segoeuib.ttf', 52), INK, 18),
                (video.get('tagline', 'Visual Studio 2026  ·  fixed by hand, then with CppPilot'), font('segoeui.ttf', 30), MUTED, 34)]
    card = cards[kind]
    lines = [(card['title']['en'], font('segoeuib.ttf', 72), INK if kind == 'end' else ACCENT, 0)]
    if card.get('subtitle'):
        lines.append((card['subtitle'], font('segoeui.ttf', 40), ACCENT, 26))
    return lines


# ---------------------------------------------------------------- takes
def load_take(name):
    data = json.loads((TAKES / (name + '.json')).read_text(encoding='utf-8'))
    data['path'] = TAKES / data['video']
    return data


def resolve(take, reference):
    """'name', 'name#2', with an optional +/-seconds offset."""
    match = re.fullmatch(r'([a-z-]+?)(?:#(\d+))?([+-]\d+(?:\.\d+)?)?', reference)
    if not match:
        raise ValueError('Bad marker reference: ' + reference)
    name, occurrence, offset = match.group(1), int(match.group(2) or 1), float(match.group(3) or 0)
    found = [m['t'] for m in take['markers'] if m['name'] == name]
    if len(found) < occurrence:
        raise ValueError(f"Marker {name}#{occurrence} not in {take['name']}")
    return found[occurrence - 1] + offset


# ---------------------------------------------------------------- subtitles
def chunks(text, limit=84):
    """Cues of at most two short lines: sentences first, then balanced groups of words,
    preferring to end a cue after a comma."""
    parts = []
    for sentence in re.split(r'(?<=[.:;!?])\s+', text.strip()):
        count = -(-len(sentence) // limit)
        target = len(sentence) / count
        current = ''
        for word in sentence.split():
            attempt = (current + ' ' + word).strip()
            full = len(attempt) > limit
            enough = len(current) >= target * 0.8 and current.endswith(',')
            if current and (full or enough or len(attempt) > target * 1.15):
                parts.append(current)
                current = word
            else:
                current = attempt
        if current:
            parts.append(current)
    return parts


def two_lines(text, width=46):
    if len(text) <= width:
        return text
    middle = len(text) // 2
    spaces = [i for i, c in enumerate(text) if c == ' ']
    split = min(spaces, key=lambda i: abs(i - middle)) if spaces else middle
    return text[:split] + '\n' + text[split + 1:]


def stamp(seconds):
    milliseconds = int(round(seconds * 1000))
    hours, rest = divmod(milliseconds, 3600000)
    minutes, rest = divmod(rest, 60000)
    return f'{hours:02}:{minutes:02}:{rest // 1000:02}.{rest % 1000:03}'


def cues_for(text, start, duration):
    parts = chunks(text)
    total = sum(len(p) for p in parts)
    cues, t = [], start
    for part in parts:
        length = duration * len(part) / total
        cues.append((t, t + length, two_lines(part)))
        t += length
    return cues


# ---------------------------------------------------------------- composition
def segment(path, source, start, length, factor, duration, audio, audio_offset, badge, fade):
    """Encodes one scene: the clip sped up by factor, the last frame held up to duration."""
    hold = max(0.0, duration - length / factor)
    filters = [f'setpts=(PTS-STARTPTS)/{factor:.5f}', f'fps={FPS}']
    if hold > 0.01:
        filters.append(f'tpad=stop_mode=clone:stop_duration={hold:.3f}')
    if badge:
        fontfile = str(FONTS / 'segoeuib.ttf').replace('\\', '/').replace(':', '\\:')
        filters.append(f"drawtext=fontfile='{fontfile}':text='{badge}':fontcolor=white:fontsize=30:"
                       f"box=1:boxcolor=0x0b1220@0.85:boxborderw=14:x=60:y=h*0.5")
    if fade:
        filters.append(f'fade=t=in:st=0:d=0.4,fade=t=out:st={duration - 0.4:.3f}:d=0.4')
    filters.append(f'trim=duration={duration:.3f}')
    inputs = ['-ss', f'{start:.3f}', '-t', f'{length:.3f}', '-i', source] if start is not None else ['-loop', '1', '-framerate', FPS, '-t', f'{duration:.3f}', '-i', source]
    audio_filter = f'adelay={int(audio_offset * 1000)}:all=1,aresample=48000,apad,atrim=duration={duration:.3f}'
    ffmpeg(*inputs, '-i', audio, '-filter_complex',
           f"[0:v]{','.join(filters)},format=yuv420p[v];[1:a]{audio_filter},aformat=channel_layouts=stereo[a]",
           '-map', '[v]', '-map', '[a]', '-c:v', 'libx264', '-preset', 'medium', '-crf', '20', '-r', FPS,
           '-c:a', 'aac', '-b:a', '128k', '-ar', '48000', path)


def compose(video, cards):
    vid = video['id']
    work = BUILD / vid
    work.mkdir(parents=True, exist_ok=True)
    MEDIA.mkdir(parents=True, exist_ok=True)
    takes = {}
    # Every scene, with the intro card first.
    scenes = [{'card': 'intro'}] + video['scenes']
    spoken = []
    for scene in scenes:
        if scene.get('card') == 'intro':
            spoken.append(video.get('introSpoken', video['intro']['en']))
        elif 'card' in scene:
            card = cards[scene['card']]
            spoken.append(card.get('spoken', card['text']['en']))
        else:
            spoken.append(scene.get('spoken', scene['en']))
    voices = synthesize(sorted(set(spoken)))
    timeline, cues = [], {lang: [] for lang in LANGS}
    position = 0.0
    files = []
    for index, (scene, text) in enumerate(zip(scenes, spoken)):
        audio = voices[text]
        narration = wav_seconds(audio)
        path = work / f'{index:02}.mp4'
        if 'card' in scene:
            kind = scene['card']
            image = work / f'{index:02}-{kind}.png'
            card_image(image, card_lines(kind, video, cards))
            duration = max(3.0, LEAD + narration + TAIL + 0.4)
            segment(path, image, None, duration, 1.0, duration, audio, LEAD, None, True)
            subtitles = video['intro'] if kind == 'intro' else cards[kind]['text']
            info = {'card': kind}
        else:
            take = takes.setdefault(scene['take'], load_take(scene['take']))
            start, end = resolve(take, scene['from']), resolve(take, scene['to'])
            length = end - start
            if scene.get('fit'):
                duration = LEAD + narration + TAIL
                factor = max(1.0, length / duration)
                duration = length / factor
            else:
                factor = float(scene.get('speed', 1.0))
                duration = length / factor
            duration = max(duration, LEAD + narration + TAIL)
            badge = f'Sped up {factor:.0f}x' if factor >= 1.8 else None
            segment(path, take['path'], start, length, factor, duration, audio, LEAD, badge, False)
            subtitles = {lang: scene[lang] for lang in LANGS}
            info = {'take': scene['take'], 'from': round(start, 2), 'to': round(end, 2), 'speed': round(factor, 2)}
        for lang in LANGS:
            cues[lang] += cues_for(subtitles[lang], position + LEAD, narration)
        timeline.append({**info, 'start': round(position, 2), 'duration': round(duration, 2), 'narration': round(narration, 2), 'text': subtitles['en']})
        position += duration
        files.append(path)
        print(f'  {vid} scene {index:2}: {duration:5.1f}s ({info})')

    # Joined without re-encoding: every segment has the same format.
    listing = work / 'segments.txt'
    listing.write_text(''.join(f"file '{f.as_posix()}'\n" for f in files), encoding='utf-8')
    joined = work / 'joined.mp4'
    ffmpeg('-f', 'concat', '-safe', '0', '-i', listing, '-c', 'copy', joined)

    for lang in LANGS:
        body = ['WEBVTT', '']
        for number, (start, end, text) in enumerate(cues[lang], 1):
            body += [str(number), f'{stamp(start)} --> {stamp(end)}', text, '']
        (MEDIA / f'{vid}.{lang}.vtt').write_text('\n'.join(body), encoding='utf-8')
        transcript = [f"# {video['code']}: {video['title'][lang]}", '']
        transcript += [entry for entry in ([video['intro'][lang]] + [
            (cards[s['card']]['text'][lang] if 'card' in s else s[lang]) for s in video['scenes']])]
        (MEDIA / f'{vid}.{lang}.md').write_text('\n\n'.join(transcript) + '\n', encoding='utf-8')

    arguments = ['-i', joined]
    for lang in LANGS:
        arguments += ['-i', MEDIA / f'{vid}.{lang}.vtt']
    arguments += ['-map', '0:v', '-map', '0:a'] + sum([['-map', f'{i + 1}:s'] for i in range(len(LANGS))], [])
    arguments += ['-c:v', 'copy', '-c:a', 'copy', '-c:s', 'mov_text', '-metadata:s:a:0', 'language=eng']
    for i, lang in enumerate(LANGS):
        arguments += [f'-metadata:s:s:{i}', f'language={ISO639_2[lang]}', f'-metadata:s:s:{i}', f'title={LANGUAGE_NAMES[lang]}']
    arguments += ['-disposition:s:0', 'default', '-metadata', f"title={video['code']}: {video['title']['en']}", '-movflags', '+faststart', MEDIA / f'{vid}.mp4']
    ffmpeg(*arguments)

    poster = video['poster']
    take = takes.setdefault(poster['take'], load_take(poster['take']))
    ffmpeg('-ss', f"{resolve(take, poster['at']):.3f}", '-i', take['path'], '-frames:v', '1', '-q:v', '3', MEDIA / f'{vid}.poster.jpg')
    return {'id': vid, 'duration': round(position, 2), 'scenes': timeline}


def main():
    storyboards = json.loads((Path(__file__).with_name('storyboards.json')).read_text(encoding='utf-8'))
    wanted = sys.argv[1:] or [v['id'] for v in storyboards['videos']]
    summary = []
    for video in storyboards['videos']:
        if video['id'] in wanted:
            print(f"Composing {video['id']}")
            summary.append(compose(video, storyboards['cards']))
    metadata = MEDIA / 'metadata.json'
    existing = json.loads(metadata.read_text(encoding='utf-8')) if metadata.exists() else []
    merged = {item['id']: item for item in existing}
    merged.update({item['id']: item for item in summary})
    metadata.write_text(json.dumps(list(merged.values()), indent=2, ensure_ascii=False), encoding='utf-8')
    for item in summary:
        print(f"{item['id']}: {item['duration']:.1f}s -> {MEDIA / (item['id'] + '.mp4')}")


if __name__ == '__main__':
    main()
