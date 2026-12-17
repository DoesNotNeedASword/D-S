"""Encode Play Mode camera captures, no interpolation or retiming. Requires PyAV."""
from pathlib import Path
import av

root = Path(__file__).resolve().parents[2]
frames = root/'Logs/Characters'
output = root/'Docs/Characters/PlayMode.mp4'
count = int((frames/'length.txt').read_text())
with av.open(str(output), mode='w', options={'movflags':'+faststart'}) as video:
    stream = video.add_stream('libx264', rate=30)
    stream.width,stream.height=1280,720
    stream.pix_fmt='yuv420p'
    stream.options={'crf':'16','preset':'fast'}
    for idx in range(count):
        with av.open(str(frames/f'reel{idx:04d}.jpg')) as still:
            frame=next(still.decode(video=0))
            frame=frame.reformat(format='yuv420p')
            frame.pts=idx
            frame.time_base=1/stream.average_rate
            video.mux(stream.encode(frame))
    video.mux(stream.encode(None))
with av.open(str(output)) as review:
    track=review.streams.video[0]
    assert sum(1 for _ in review.decode(video=0))==count
    print(track.codec_context.name,count,'frames',track.average_rate,'fps',float(track.duration*track.time_base),'s')
