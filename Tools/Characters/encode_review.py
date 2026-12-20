"""Encode Play Mode camera captures, no interpolation or retiming. Requires PyAV."""
from pathlib import Path
import argparse
import av

root = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--customer', action='store_true')
parser.add_argument('--logs', type=Path, default=root/'Logs')
args = parser.parse_args()
frames = args.logs/('Customers' if args.customer else 'Characters')
output = root/'Docs'/('Customers/Shopping.mp4' if args.customer else 'Characters/PlayMode.mp4')
output.parent.mkdir(parents=True, exist_ok=True)
count = int((frames/'length.txt').read_text())
with av.open(str(output), mode='w', options={'movflags':'+faststart'}) as video:
    stream = video.add_stream('libx264', rate=30)
    stream.width,stream.height=1280,720
    stream.pix_fmt='yuv420p'
    stream.options={'crf':'22' if args.customer else '16','preset':'medium' if args.customer else 'fast'}
    for idx in range(count):
        path = frames/'movie'/f'img{idx:04d}.jpg' if args.customer else frames/f'reel{idx:04d}.jpg'
        with av.open(str(path)) as still:
            frame=next(still.decode(video=0))
            frame=frame.reformat(width=stream.width, height=stream.height, format='yuv420p')
            frame.pts=idx
            frame.time_base=1/stream.average_rate
            video.mux(stream.encode(frame))
    video.mux(stream.encode(None))
with av.open(str(output)) as review:
    track=review.streams.video[0]
    assert sum(1 for _ in review.decode(video=0))==count
    print(track.codec_context.name,count,'frames',track.average_rate,'fps',float(track.duration*track.time_base),'s')
