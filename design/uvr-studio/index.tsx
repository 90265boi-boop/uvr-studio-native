import { AudioLines, ChevronDown, CirclePlay, FolderOpen, Layers, Mic2, Music2, Play, Settings2, Trash2 } from 'lucide-react'
import { Button, Stage, States, Window, type Act, type Layout } from '../../kit'
import './uvr.css'

// A modern desktop interface for UVR: one file in, two stems out.
// Story: the pointer presses Separate, the progress fills, the two stem rows
// become real (brighter, playable), the payoff holds, then Clear puts the
// outputs away so the loop rewinds with a cause.

type Status = 'idle' | 'running' | 'done'

type S = {
  status: Status
  progress: number
  outputs: boolean
}

const initial: S = { status: 'idle', progress: 0, outputs: false }
const POSTER: S = { status: 'done', progress: 100, outputs: true }

const REST = { wide: { x: 500, y: 272 }, compact: { x: 300, y: 183 } }

function bars(count: number, seed: number) {
  return Array.from({ length: count }, (_, i) => {
    const noise = Math.sin((i + seed) * 12.9898) * 43758.5453
    const r = noise - Math.floor(noise)
    const env = Math.sin((i / (count - 1)) * Math.PI)
    return 0.16 + env * (0.34 + r * 0.46)
  })
}

const INPUT_WAVE = bars(78, 2)
const VOCAL_WAVE = bars(42, 17)
const INST_WAVE = bars(42, 29)

function Waveform({ data, className, active = 1 }: { data: number[]; className?: string; active?: number }) {
  return (
    <span className={`uv-wave${className ? ` ${className}` : ''}`}>
      {data.map((h, i) => (
        <span key={i} className="uv-wave__bar" data-on={i / (data.length - 1) <= active || undefined} style={{ height: `${Math.round(h * 100)}%` }} />
      ))}
    </span>
  )
}

function Rail() {
  return (
    <div className="uv-rail">
      <div className="uv-mark">UVR</div>
      <nav className="uv-navs">
        <span className="uv-nav" data-active data-cursor="pointer"><AudioLines size={17} strokeWidth={1.8} /></span>
        <span className="uv-nav" data-cursor="pointer"><FolderOpen size={17} strokeWidth={1.8} /></span>
        <span className="uv-nav" data-cursor="pointer"><Layers size={17} strokeWidth={1.8} /></span>
      </nav>
      <span className="uv-nav uv-nav--foot" data-cursor="pointer"><Settings2 size={17} strokeWidth={1.8} /></span>
    </div>
  )
}

function StemRow({ kind, active }: { kind: 'vocals' | 'instrumental'; active: boolean }) {
  const vocal = kind === 'vocals'
  return (
    <div className="uv-row" data-active={active || undefined} data-kind={kind}>
      <span className="uv-row__glyph">{vocal ? <Mic2 size={16} strokeWidth={1.8} /> : <Music2 size={16} strokeWidth={1.8} />}</span>
      <div className="uv-row__main">
        <div className="uv-row__top">
          <span className="uv-row__name">{vocal ? 'Vocals' : 'Instrumental'}</span>
          <span className="uv-row__meta">WAV · 44.1 kHz</span>
        </div>
        <Waveform data={vocal ? VOCAL_WAVE : INST_WAVE} className="uv-wave--row" active={active ? 1 : -1} />
      </div>
      <span className="uv-row__time">3:42</span>
      <span className="uv-play" data-on={active || undefined}>{vocal ? <Play size={12} strokeWidth={2} /> : <Play size={12} strokeWidth={2} />}</span>
    </div>
  )
}

function Output({ s }: { s: S }) {
  return (
    <section className="uv-output">
      <div className="uv-output__head">
        <div className="uv-output__title">
          <span className="uv-label">Output</span>
          <span className="uv-status" data-on={s.status === 'running' || undefined}>{Math.round(s.progress)}%</span>
        </div>
        <span className="uv-iconbtn" data-target={s.outputs ? 'clear' : undefined} data-disabled={!s.outputs || undefined}>
          <Trash2 size={14} strokeWidth={1.8} />
        </span>
      </div>
      <span className="uv-track" data-on={s.status === 'running' || undefined}>
        <span className="uv-track__fill" style={{ width: `${s.progress}%` }} />
      </span>
      <div className="uv-rows">
        <StemRow kind="vocals" active={s.outputs} />
        <StemRow kind="instrumental" active={s.outputs} />
      </div>
      <div className="uv-output__foot">
        <span className="uv-output__path"><FolderOpen size={12} strokeWidth={1.8} />~/Music/UVR</span>
        <span className="uv-output__ready" data-on={s.outputs || undefined}>Ready</span>
      </div>
    </section>
  )
}

function Settings() {
  return (
    <section className="uv-settings">
      <div className="uv-group">
        <span className="uv-label">Model</span>
        <div className="uv-model" data-cursor="pointer">
          <span className="uv-model__tile"><AudioLines size={15} strokeWidth={1.8} /></span>
          <div className="uv-model__text">
            <span className="uv-name">MelBand RoFormer</span>
            <span className="uv-meta">Kim Vocal 2 · MDX-Net</span>
          </div>
          <ChevronDown size={14} strokeWidth={1.8} className="uv-model__chev" />
        </div>
      </div>

      <div className="uv-group">
        <span className="uv-label">Stems</span>
        <div className="uv-chips">
          <span className="uv-chip" data-on data-cursor="pointer"><Mic2 size={13} strokeWidth={1.9} />Vocals</span>
          <span className="uv-chip" data-on data-cursor="pointer"><Music2 size={13} strokeWidth={1.9} />Instrumental</span>
        </div>
      </div>

      <div className="uv-group">
        <span className="uv-label">Format</span>
        <div className="uv-format">
          <span className="uv-format__value">WAV · 44.1 kHz</span>
          <ChevronDown size={14} strokeWidth={1.8} className="uv-model__chev" />
        </div>
      </div>

      <div className="uv-group uv-group--slider">
        <div className="uv-slider__head">
          <span className="uv-label">Aggression</span>
          <span className="uv-slider__value">10</span>
        </div>
        <div className="uv-slider">
          <span className="uv-slider__fill" />
          <span className="uv-slider__thumb" />
        </div>
      </div>
    </section>
  )
}

function SeparateButton({ s }: { s: S }) {
  return (
    <Button variant="primary" size="medium" data-target="separate" data-disabled={s.status === 'running' || undefined}>
      <States value={s.status === 'running' ? 'running' : 'idle'} states={{ idle: 'Separate', running: 'Separating' }} />
    </Button>
  )
}

function WideScene({ s }: { s: S }) {
  return (
    <Window sidebar={<Rail />} sidebarWidth={68} title="Separate" toolbar={
      <div className="uv-tools">
        <span className="uv-iconbtn" data-cursor="pointer"><Settings2 size={15} strokeWidth={1.8} /></span>
        <span className="uv-iconbtn" data-cursor="pointer"><FolderOpen size={15} strokeWidth={1.8} /></span>
        <SeparateButton s={s} />
      </div>
    } className="uv-win" body={{ className: 'uv-body' }}>
      <div className="uv-app">
        <section className="uv-input">
          <div className="uv-input__top">
            <span className="uv-file">
              <span className="uv-file__glyph"><AudioLines size={16} strokeWidth={1.9} /></span>
              <span className="uv-file__text">
                <span className="uv-name">Midnight Drive.wav</span>
                <span className="uv-meta">3:42 · 44.1 kHz · Stereo</span>
              </span>
            </span>
            <span className="uv-change" data-cursor="pointer">Change</span>
          </div>
          <div className="uv-input__wave">
            <span className="uv-transport" data-cursor="pointer"><Play size={13} strokeWidth={2.2} /></span>
            <Waveform data={INPUT_WAVE} />
          </div>
        </section>

        <div className="uv-lower">
          <Settings />
          <Output s={s} />
        </div>

      </div>
    </Window>
  )
}

function CompactScene({ s }: { s: S }) {
  return (
    <div className="uv-compact">
      <div className="uv-compact__bar">
        <span className="uv-compact__title">Separate</span>
        <SeparateButton s={s} />
      </div>
      <div className="uv-compact__body">
        <section className="uv-input uv-input--compact">
          <div className="uv-input__top">
            <span className="uv-file">
              <span className="uv-file__glyph"><AudioLines size={15} strokeWidth={1.9} /></span>
              <span className="uv-file__text">
                <span className="uv-name">Midnight Drive.wav</span>
                <span className="uv-meta">3:42 · 44.1 kHz</span>
              </span>
            </span>
            <span className="uv-change" data-cursor="pointer">Change</span>
          </div>
          <div className="uv-input__wave uv-input__wave--compact">
            <span className="uv-transport uv-transport--line" data-cursor="pointer"><CirclePlay size={28} strokeWidth={1.6} /></span>
            <Waveform data={INPUT_WAVE.slice(0, 46)} />
          </div>
        </section>

        <section className="uv-settings uv-settings--compact">
          <div className="uv-model" data-cursor="pointer">
            <span className="uv-model__tile"><AudioLines size={14} strokeWidth={1.8} /></span>
            <div className="uv-model__text">
              <span className="uv-name uv-name--compact">MelBand RoFormer</span>
              <span className="uv-meta">Kim Vocal 2</span>
            </div>
            <ChevronDown size={13} strokeWidth={1.8} className="uv-model__chev" />
          </div>
          <div className="uv-chips uv-chips--compact">
            <span className="uv-chip" data-on data-cursor="pointer"><Mic2 size={12} strokeWidth={1.9} />Vocals</span>
            <span className="uv-chip" data-on data-cursor="pointer"><Music2 size={12} strokeWidth={1.9} />Instrumental</span>
          </div>
        </section>

        <Output s={s} />
      </div>
    </div>
  )
}

async function script(a: Act<S>) {
  await a.wait(800)

  a.mark('separate')
  await a.move({ at: 'separate', x: 0.82, y: 0.5 })
  await a.wait(420)
  await a.click()
  await a.set({ status: 'running', progress: 4 })
  await a.wait(240)

  a.mark('progress')
  for (const p of [13, 26, 39, 51, 63, 74, 84, 92, 98, 100]) {
    await a.set({ progress: p })
    await a.wait(300)
  }

  a.mark('done')
  await a.set({ status: 'done', outputs: true })
  await a.wait(2500)

  a.mark('clear')
  await a.move({ at: 'clear', x: 0.5, y: 0.5 })
  await a.wait(320)
  await a.click()
  await a.set({ outputs: false, status: 'idle', progress: 0 })
  await a.wait(760)
  await a.move(REST)
  await a.wait(320)
}

export default function UVRStudio() {
  return (
    <Stage
      width={1000}
      height={560}
      compact={{ below: 640, width: 358, height: 520 }}
      theme="dark"
      accent="#8fe0a8"
      initial={initial}
      poster={POSTER}
      script={script}
      cursor={{ at: REST }}
      className="uv"
    >
      {(s, _rect, layout: Layout) => (layout === 'compact' ? <CompactScene s={s} /> : <WideScene s={s} />)}
    </Stage>
  )
}
