// Original, layered bust art. Run with node tools/godot/paint-oath.mjs.
// Paint at double resolution. Only the moving part of the face is stored per expression.
import sharp from 'sharp'
import { mkdir } from 'node:fs/promises'

const output = new URL('../../godot/assets/illustrations/', import.meta.url)
await mkdir(output, { recursive: true })
const palette = {
  // hair: light, midtone, shadow, ink. Eyes: high, base, depth. Coat: high, base, depth.
  lilac:   'fff5ff dac6fc 9177cb 4b3d7c ffa9fb 9951ec 44217d ffffff e1dfff 857ac3',
  vellica: '8dc6ff 405da4 253065 181a43 5ffffe 209cf4 10337e 6be2ff 2d63b2 1b235c',
  lucy:    'ffffba b6df83 4a9f79 2b5557 ffff7d 78da53 155960 f4ffbf 58b785 215263',
  scarlet: 'ff9588 e3375a 96123e 480d36 ffb447 fb384b 910837 ff718c a92247 410d34',
  haru:    '8998d5 3b466e 242945 141430 79fff2 1fbbfd 2949a9 5dc7fb 3054ab 131747',
}

function paint(name, blink, mood = '') {
  const [light, hair, shade, ink, shine, iris, deep, silk, cloth, hem] = palette[name].split(' ')
  const lily = name === 'lilac', archer = name === 'vellica', leaf = name === 'lucy'
  const queen = name === 'scarlet', boy = name === 'haru'
  const happy = mood === 'happy', startled = mood === 'surprise', sad = mood === 'sad', intent = mood === 'focus'
  const angle = lily ? -7 : archer ? 4 : leaf ? 8 : queen ? -3 : 2
  const parts = []
  const add = s => parts.push(s)
  const color = c => c === 'none' ? c : c.startsWith('@') ? `url(#${c.slice(1)})` : `#${c}`
  const group = (t, opacity = 1) => add(`<g transform="${t}" opacity="${opacity}">`)
  const end = () => add('</g>')
  function path(fill, d, edge = 'none', w = 2, alpha = 1) {
    add(`<path fill="${color(fill)}" d="${d}" stroke="${color(edge)}" stroke-width="${w}" opacity="${alpha}"/>`)
  }
  const line = (c, d, w = 1.6, a = 1) => path('none', d, c, w, a)
  function oval(c, x, y, rx, ry = rx, a = 1) {
    add(`<ellipse fill="${color(c)}" cx="${x}" cy="${y}" rx="${rx}" ry="${ry}" opacity="${a}"/>`)
  }
  function grad(id, stops, direction = 'x2="0%" y2="100%"') {
    const tag = direction.startsWith('c') ? 'radialGradient' : 'linearGradient'
    add(`<${tag} id="${id}" ${direction}>`)
    for (const s of stops.split(' ')) {
      const [at, c, a] = s.split(':')
      add(`<stop offset="${at}%" stop-color="${color(c)}" stop-opacity="${a ?? 1}"/>`)
    }
    add(`</${tag}>`)
  }
  function clip(id, d) {
    add(`<defs><clipPath id="${id}"><path d="${d}"/></clipPath></defs><g clip-path="url(#${id})">`)
  }
  function star(x, y, radius, c = 'fffcec') {
    group(`translate(${x} ${y}) scale(${radius / 10})`)
    path(c, 'M0 -14Q1 -1 10 0Q1 1 0 14Q-1 1 -10 0Q-1 -1 0 -14')
    end()
  }
  function jewel(x, y, r) {
    group(`translate(${x} ${y}) scale(${r/24})`)
    path('@gold', 'M0 -47Q4 -21 34 0Q5 23 0 47Q-5 23 -34 0Q-4 -21 0 -47', '723b47', 1.7)
    path('@iris', 'M0 -28L20 0L0 29L-20 0Z', deep, 2)
    path(shine, 'M0 -28L-8 0H-20ZM20 0L0 11V27Z')
    path(deep, 'M-8 0L0 11L-20 0ZM20 0L0 -10V-28Z')
    star(-4,-7,9); star(12,7,3); star(5,-36,7)
    end()
  }
  function flower(x, y, scale, tilt = 0) {
    group(`translate(${x} ${y}) rotate(${tilt}) scale(${scale})`)
    for (let i = 0; i < 5; i++) {
      group(`rotate(${72*i})`)
      path('@petal','M0 3C-14 -9 -29 -37 -5 -43L1 -39L8 -44Q36 -32 0 3',shade,1.5)
      path('fffaff','M1 -5Q-9 -20 -7 -37Q1 -31 1 -5')
      line('fff2b6','M0 0L-4 -20',2); oval('ffbf59',-4,-19,2.5)
      end()
    }
    oval('ae601d',0,0,8); oval('@gold',0,-1,7); star(-3,-4,5)
    end()
  }
  function feather(x, y, size, tilt, c) {
    group(`translate(${x} ${y}) rotate(${tilt}) scale(${size})`)
    path(c,'M0 0Q-42 -41 -3 -112Q25 -74 18 -55L9 -49L19 -51Q21 -24 0 0',ink,1.8)
    path('@gold','M-2 5L-4 -39L-12 -61L-4 -49L-3 -98L1 -47L12 -62L1 -38L2 0Z')
    end()
  }
  add('<svg xmlns="http://www.w3.org/2000/svg" width="1800" height="1760" viewBox="0 0 900 880" stroke-linecap="round" stroke-linejoin="round">')
  grad('locks',`0:${light} 21:${hair} 44:${hair} 74:${shade} 100:${ink}`)
  grad('crown',`0:${light} 25:${hair} 38:${light} 60:${hair} 100:${shade}`, 'cx="42%" cy="25%" r="74%"')
  grad('tail',`0:${shade} 28:${hair} 62:${hair} 93:${light} 100:${hair}`, 'x2="97%" y2="30%"')
  grad('low',`0:${ink} 66:${shade} 100:${hair}`)
  grad('skin','0:f297a0 27:ffc2bb 55:fff3e9 79:fff5ec 100:ffd1c6')
  grad('peach','0:e89896 44:ffcabf 100:fff1e2')
  grad('flush','0:ff8292:0.62 60:ff928c:0.29 100:ffb080:0','cx="50%" cy="50%" r="50%"')
  grad('glow','0:fff8ec:0.86 60:ffeded:0.24 100:ffd9e0:0','cx="50%" cy="50%" r="50%"')
  grad('gold','0:fffcc9 18:ffe09a 39:bd7041 54:fff3a1 68:fff6dd 92:e09d50 100:935337','x2="35%" y2="90%"')
  grad('iris',`0:160e37 34:${deep} 68:${iris} 100:${shine}`)
  grad('cloth',`0:${silk} 33:${cloth} 100:${hem}`,'x2="86%" y2="56%"')
  grad('silk',`0:${hem} 32:${cloth} 50:${silk} 78:${cloth} 100:${hem}`,'x2="96%" y2="30%"')
  grad('uniform','0:161535 44:414169 55:30305b 100:141329','x2="100%" y2="50%"')
  grad('pearl','0:fffceb 38:f9faff 55:d4d7fc 83:fbffff 100:9890c5')
  grad('petal',`0:ffffff 32:fffdec 92:${hair}`)
  grad('lash',`0:301229 51:25132c 100:${ink}`,'x2="100%" y2="0%"')
  const long = (d,c='@tail',w=2.4) => path(c,d,ink,w)
  // Silhouette, trailing locks and ribbon ends.
  if (!boy) {
    long('M230 175C196 325 205 457 106 554C183 533 208 501 234 445C211 579 103 576 57 695Q128 606 174 645L160 737L634 825Q709 680 804 687C654 655 694 517 768 482C616 534 584 319 550 199Z','@low')
    if (archer) {
      long('M448 116Q597 -25 694 141C750 235 728 289 856 290Q811 319 732 275Q764 350 881 335C764 441 747 510 618 407C670 469 699 457 755 454Q618 553 542 356Z')
      line(light,'M551 113C719 57 650 319 857 309M582 157Q680 377 799 358',3)
      path('@silk','M522 202Q648 465 803 517L743 530L759 593Q555 472 522 202',ink)
    } else {
      long('M475 175C623 243 581 430 845 339C786 399 732 413 646 389Q741 453 856 401C725 556 551 477 512 352')
      long('M476 265C574 526 718 442 867 539Q768 519 715 537Q794 554 823 602C701 524 619 713 534 523C565 588 641 595 671 579C595 685 505 561 457 413Z')
      line(light,'M546 279Q668 495 852 315M600 451Q749 515 820 459M549 394C679 610 716 496 882 580',3)
      path(shade,'M597 369Q713 460 827 415Q703 493 597 369M558 453Q611 530 754 504Q584 577 558 453', 'none', 0,.65)
      long('M277 213C235 407 210 450 52 490Q123 508 183 469Q118 550 24 523C148 622 271 455 273 354Z')
      line(light,'M218 384Q138 518 25 466M223 403Q128 577 54 538',2.4)
    }
    line(hair,'M205 279C185 470 101 437 44 493M532 279C656 408 756 273 848 365M612 369C800 591 796 402 888 463',1.8)
  }
  // The fitted high collar and star clasp belong to the same order. The outer
  // mantle is different for the healer, archer, queen and swordsman.
  const panel = lily || leaf ? '@pearl' : '@uniform'
  const outer = queen ? '@uniform' : '@cloth'
  path('@peach','M300 362L452 348Q418 474 484 498L561 558L338 679L202 549L291 493Q332 467 300 362','894452',2.5)
  path('b44869','M310 398L442 374L439 423Q374 460 320 464Z','none',0,.46)
  path(outer,'M309 473C226 516 181 476 126 566Q105 618 110 698L43 883L775 900Q680 699 662 578C637 504 509 519 445 467L362 557Z',ink,3.5)
  path(hem,'M139 573Q183 536 194 528L142 692L92 802L160 793L147 848L200 775L221 680L248 526Q197 509 139 573')
  path(panel,'M267 504Q313 518 349 591L474 503L592 574L580 721L654 900H157L198 775Q149 690 267 504',ink,3)
  path(hem,'M179 699Q223 789 398 732Q323 762 283 769L316 781L207 801ZM397 568L543 659L507 758L433 676L387 774L416 662Z','none',0,.42)
  path('@uniform','M266 599Q299 671 302 783L267 900H338Q309 686 379 600L349 564Z',ink,2)
  line('@gold','M256 601Q332 740 257 891M387 602Q308 751 354 900',5)
  for (let y=694; y<890; y+=69) jewel(314,y,10)
  path('@uniform','M289 459L308 443Q352 482 451 438L455 502L389 595L348 620L268 514Z',ink,3)
  line('@gold','M306 452Q357 489 453 447M294 477L350 545L455 466M280 512L346 599L441 512',4)
  line('fff5cc','M306 447Q357 484 449 442',1.6)
  // Gold braid on the border of the cape.
  path(outer,'M348 546L282 470L269 436L187 494L140 502L98 611L163 591L101 754L198 661L167 712Z',ink,3)
  path(outer,'M363 547L483 438L525 478L647 501L696 607L635 589Q661 757 815 845Q619 833 540 720L574 822Q476 683 363 547',ink,3)
  path(hem,'M458 565Q530 567 629 616L524 583Q596 697 700 761L623 729L693 793Q547 732 458 565', 'none',0,.64)
  path(silk,'M393 534L482 451L507 482L454 531L572 497L532 523L666 556L484 543L555 586Z','none',0,.68)
  line('@gold','M173 690L339 544L267 451L196 503L145 511L113 593L212 550L154 655L304 545M380 550L481 451L522 487L641 509L683 595L596 563L638 714L522 602L561 734L380 550',6)
  line('fffadd','M111 588L220 545M387 540L483 448L522 484L640 505M401 558L527 615',1.9)
  for (const side of [-1,1]) {
    group(`translate(354 537) scale(${side} 1)`)
    path('@silk', 'M7 7Q80 -33 102 -29Q107 5 87 35L33 26L108 133L58 120L37 156L14 34Z',ink,2.8)
    path(hem, 'M14 7L90 -17L55 8L83 20L27 14L76 112Z')
    line('@gold','M95 -27Q96 9 84 32M56 124L83 110',3)
    end()
  }
  line('@gold','M383 562Q517 722 597 557M395 568Q531 674 604 551',2.6)
  jewel(599,555,13)
  for (let i=0;i<22;i++) {
    const t=i/21
    oval('@gold',395+t*163,564-127*t*t+123*t,4.7,5.8)
  }
  if (boy || archer) {
    path('@silk','M173 449Q165 515 293 552L359 553L291 590L180 526L126 520Q218 660 364 616L452 593L715 706L622 619L758 658Q710 558 603 509L506 411Q400 533 300 545Z',ink,3)
    path(hem,'M163 542Q327 630 435 519Q365 617 248 598L292 608Q204 604 163 542M472 556L503 456L609 541L524 523L586 561Z')
    line('@gold','M165 569Q246 642 393 591M369 530L505 430L635 553',5)
  }
  if (queen) {
    path('@cloth', 'M321 550L206 373L127 452L180 437L175 485L137 534L256 498L321 555M390 548L569 343L594 427L745 445L629 495L678 562L573 518L431 600Z',ink,4)
    line('@gold','M389 553L567 357L584 436L711 449L574 458L478 522M313 550L201 388L152 429',6)
  }
  jewel(352,548,32)
  if (leaf) for (const [x,y,t] of [[462,524,44],[501,540,66],[504,565,97],[484,541,9]]) feather(x,y,.72,t,'@silk')
  if (leaf) { flower(481,541,.8,7); flower(536,559,.51,-12) }
  // Head turn and gaze are independent of the shoulders.
  group(`rotate(${angle} 364 342)`)
  long(boy ? 'M227 356L174 330L188 298L154 308L190 150Q232 28 385 54Q551 35 584 228L571 265L604 323L562 312L581 361L532 339L551 395L491 371L494 419L457 380Z' : 'M207 350Q156 293 190 150Q232 28 385 54Q551 35 584 228Q606 385 474 415Z','@low')
  const face = boy ? 'M219 222L515 160L509 341L469 381L348 451L333 452L239 373Q221 346 219 222Z' : 'M218 210L504 158L511 301Q492 362 463 383C435 407 367 442 341 444Q325 445 273 402Q229 371 225 338Q214 290 218 210Z'
  path('@skin',face,'814355',2.7)
  clip('face',face)
  path('dc6375','M205 270L226 356L257 383Q213 322 260 219L288 251L317 218L312 265L357 226L388 253L404 221L486 280L467 226L503 365L543 204L250 111Z','none',1,.37)
  line('fff9db','M226 304Q217 374 330 438',4)
  for (const x of [253,442]) {
    oval('@flush',x,344,boy ? 39 : 66,boy ? 13 : 34,boy ? .34 : .78)
    if (!boy) for (let j=0;j<6;j++) line('f67982',`M${x-23+j*8} 338l-4 9`,1.4,.56)
    oval('fffef7',x+8,338,4,2.5,.9)
  }
  end()
  path('@peach','M496 302C548 245 557 320 516 351Q480 377 475 354', '884156',2.3)
  line('bf6071','M506 316Q536 280 530 317Q510 311 512 337',3)
  function eye(x,y,sx,sy,id) {
    group(`translate(${x} ${y}) scale(${sx} ${sy})`)
    const sharp = boy || queen || archer
    const shape = 'M-50 6Q-24 -48 47 -29Q52 4 30 28Q-16 43 -50 6Z'
    if (mood) {
      const brow = intent ? 'M-49 -24Q-13 -41 42 -67Q5 -41 -45 -16Z'
        : sad ? 'M-46 -63Q-26 -42 42 -43Q-13 -33 -47 -54Z'
        : startled ? 'M-45 -61Q-12 -90 43 -64Q-9 -80 -43 -54Z'
        : 'M-43 -43Q-5 -73 43 -50Q-8 -63 -41 -37Z'
      path(ink,brow,ink,1.3)
    } else {
      line(ink,sharp ? 'M-51 -36Q26 -73 48 -57' : 'M-46 -56Q-2 -79 45 -57',4,.9)
      path(ink,sharp ? 'M-51 -36Q5 -59 33 -61Q-8 -56 -45 -27Z' : 'M-41 -58Q-3 -83 42 -59Q-6 -72 -38 -51Z')
    }
    if (blink) {
      path('@lash', 'M-49 11Q-9 -21 39 -2L61 -9L50 2L67 1Q53 16 35 10Q-6 -8 -49 11')
      line('b66d70','M-40 0Q-2 -22 32 -10',1.6); end(); return
    }
    if (mood) group(intent ? 'rotate(-12) scale(1 .74)' : sad ? 'rotate(9) scale(1 .84)' : startled ? 'scale(1 1.17)' : 'scale(1 .85)')
    path('fffdf9',shape)
    clip(id,shape)
    path('cec1de','M-59 -45H62L47 -7Q-12 -26 -49 14Z')
    group(`translate(${sx<0 ? 2:-6} ${sad ? 4 : -5})${startled ? ' scale(.79)' : ''}`)
    oval('291736',0,0,34,44); oval('@iris',0,1,31,41)
    path(shine,'M-26 12Q0 44 28 11Q16 45 0 41Q-20 40 -26 12', 'none', 1, .9)
    for(let j=-5;j<=5;j++) {
      group(`rotate(${j*12})`); line('fffcb4',`M0 ${j%2 ? 28:22}V36`,1.6,.64); end()
    }
    oval(deep,0,0,18,28,.79); oval('251334',0,-3,12,21)
    oval(iris,0,13,7,6,.63); oval(shine,0,22,6,3.5)
    oval('96c6ff',-14,-20,17,9,.43); oval('ff9be3',22,-9,7,4,.68)
    star(1,4,5); star(16,20,5,'fffab6')
    end();end()
    line('9a4b63','M-40 -16Q-3 -53 42 -39',1.8)
    path('@lash','M-50 9Q-33 -41 31 -38Q46 -36 58 -47L52 -35L70 -42Q64 -30 54 -27Q56 -5 36 21Q48 -8 41 -24Q-17 -43 -50 9')
    if(!boy) path('@lash','M23 -32L42 -47L37 -33L53 -41L46 -27L65 -24L49 -17L59 -12L45 -10Z')
    line('693144','M-21 29Q0 39 25 29L31 32M32 25L39 27',1.8)
    oval('fff',-19,-17,9,7); oval('fff',-31,-5,3,2.6); oval('fff',16,14,3.6,4)
    if (happy) star(3,5,9,'fff9b8')
    if (sad) {
      path('c9eaff','M-14 30Q4 34 32 25Q30 40 21 38Q6 35 -14 34Z','829dcc',1,.88)
      oval('fff',22,31,6,2.5)
    }
    if (mood) end()
    end()
  }
  const h = boy ? .7 : queen ? .84 : archer ? .92 : leaf ? 1.06 : 1
  eye(273,289,-.79,h,'far'); eye(420,290,1.02,h,'near')
  path('db7477','M321 331L314 345L324 349L319 344Z'); oval('fff',316,335,2.6,3)
  if (startled) {
    oval('9b4357',341,385,12,16); oval('fb8f99',341,391,9,7)
  } else if (sad || intent) {
    line('973f53',sad ? 'M319 391Q339 374 362 389' : 'M313 386Q333 381 366 382',3.2)
    oval('fff',342,396,5,2)
  } else if (leaf || happy) {
    path('d34967','M315 382Q336 390 373 372Q358 405 342 403Q327 402 315 382Z','9a405c',2.1)
    path('ff94a0','M327 395Q339 388 359 395Q339 410 327 395'); path('fff9e9','M321 384Q341 389 366 377Q338 394 321 384')
  } else {
    oval('@flush',343,389,29,9,.61)
    line('973f53',boy || archer ? 'M321 388Q337 382 348 384M352 384L359 385' : queen ? 'M319 385Q352 389 375 372' : 'M319 382Q336 390 348 385M351 385Q360 383 367 377',2.5)
    oval('fff',343,393,6,2.1)
  }
  if (queen) oval('6c2340',461,336,2.5)
  // Fringe, hair lighting and ornaments.
  const fringe = boy
    ? 'M207 297L162 309L179 231L129 252L181 161L134 124L216 126L197 66L263 96L285 39L345 71L429 15L413 66L496 32L482 89L574 78L548 147L625 178L558 200L608 251L551 250L572 306L511 278L480 367L468 225L417 252L456 182L342 269L368 190L272 271L291 219L223 275L229 227Z'
    : queen || archer
    ? 'M228 313Q145 217 221 118C261 58 332 41 377 69Q496 30 568 154Q600 216 539 306L487 339L470 237L500 277Q384 216 363 140Q333 221 274 252L303 208L235 263L253 214Z'
    : leaf
    ? 'M213 347Q163 295 182 190Q161 91 285 73Q349 28 403 68C512 42 596 169 560 289L487 318Q481 240 444 203L458 248Q396 213 375 167Q375 226 385 253L305 219L328 190Q284 240 249 245L265 208Q226 242 213 347Z'
    : 'M213 321C150 240 176 119 261 78Q342 23 428 60Q557 69 576 217L526 314L487 344L460 227L467 252Q409 241 384 174L393 236L365 224L374 248L326 231Q307 190 330 141Q294 180 296 233L256 246L260 222L239 255L233 213Z'
  long(fringe,'@crown',2.8)
  clip('bangs',fringe)
  path(shade,'M222 226Q180 157 261 96Q195 173 285 251L242 295L232 227L204 305L161 230L176 135ZM359 136L397 109Q375 144 477 256L411 196L427 243L379 196ZM439 103Q533 164 510 249Q515 213 465 192L482 255L465 242L499 341L596 256L495 112Z','none',1,.56)
  if(lily) path(light,'M334 96Q309 177 348 231L363 219Q322 152 350 117L343 133Z')
  for(let j=0;j<15;j++) {
    const t=j/14, x=222+t*306
    line(ink,`M${331+t*54} 69Q${x+(t-.5)*59} ${69+32*Math.sin(j)} ${x} ${214+42*Math.cos(j*2)}`,j%3===0?1.8:1,.42)
  }
  path('fff9ee','M166 150L187 159L240 127L227 142Q273 110 313 125L299 130L316 130L284 149L284 142L261 152L263 145L247 169L241 157L224 172L219 159L180 201ZM372 121L389 126L384 119L413 124L401 108Q462 117 505 153L487 128L561 181L528 174L533 186L510 171L512 179L480 152L486 170L443 141L433 149L423 138L405 140L401 131Z','none',0,boy?.36:.65)
  line('fff7e1','M191 181Q232 125 275 131M419 118Q477 125 494 148',3.2,.95)
  path(boy ? light : 'fff9ec','M185 244Q159 85 340 45Q167 38 160 235ZM404 27Q582 90 560 285Q623 127 482 40Z','none',0,.9)
  end()
  line(ink,'M359 61Q291 13 202 102M351 65Q392 24 433 41M215 260Q211 302 236 319',1.8)
  if (!boy) {
    if (queen || archer) {
      long('M367 122Q372 216 286 266Q346 208 367 122','@locks',1.4)
      line(hair,'M392 185Q352 102 291 136M449 92Q383 78 373 117',2)
    } else {
      long('M309 137Q276 192 292 276Q258 223 309 137','@locks',1.4)
      line(hair,'M349 112Q340 173 386 269M381 149Q440 267 472 257',2)
    }
    long('M234 169Q185 266 227 371Q253 460 168 519Q229 447 192 365Q153 265 234 169','@locks',1.8)
    long('M479 177C517 297 456 344 475 432Q514 509 646 543Q534 495 518 423C493 330 582 226 479 177','@locks',2.2)
    line(light,'M493 205C544 292 429 394 529 475M199 275Q171 325 220 393',3)
    line(ink,'M489 218C518 331 429 366 497 452M268 123Q187 181 223 275',1.3)
    if (lily || leaf) {
      long('M548 235C583 416 432 425 501 576Q537 666 678 650Q550 689 482 603Q409 506 497 372Z','@tail')
      line(light,'M521 350C449 453 405 609 601 646M561 271Q585 349 504 425',3)
      line(ink,'M463 435Q402 564 517 644M552 329C538 433 465 513 551 567',1.45)
    }
    if(leaf) {
      for(let j=0;j<7;j++) {
        group(`translate(${493+j*10+Math.sin(j*.6)*28} ${272+j*37}) rotate(${-9+j*4})`)
        long('M0 -10Q-43 -16 -21 30L5 53Q44 14 18 -9Q-6 -10 -10 21Z','@crown',1.6)
        line('fffadd','M-18 1L-12 12M7 2L15 -2',2.6);end()
      }
      flower(530,526,.59)
    }
    for (let j=0;j<5;j++) oval('@gold',508,328+j*11,3.3,5)
    jewel(507,396,13)
  }
  if (lily || leaf) {
    for(const [tilt,k] of [[-12,.68],[36,.96],[81,.94],[123,.64]]) feather(516,222,k,tilt,leaf?'@silk':'@gold')
    flower(530,223,1.16,12); flower(483,189,.72,-11); flower(568,266,.65,-6)
    if(leaf) { flower(216,198,.64); flower(237,164,.48,-14) }
    for (const [x,y,r] of [[507,275,10],[559,161,9],[608,231,7],[474,146,5],[179,244,6]]) star(x,y,r)
  } else if (archer || boy) {
    for (let i=0;i<3;i++) feather(506,231, (1.1-i*.19)*(boy?.73:1.15),42+23*i,i===1?'@silk':'@pearl')
    jewel(500,233,21)
    line('@gold','M234 164L197 207M242 170L199 220',5)
  } else {
    path('@gold','M232 132L213 52L274 96L300 33L352 87L414 10L450 84L523 52L486 143Q363 94 232 132Z','6e2d39',2.5)
    path('@uniform','M242 118L232 81L277 110L301 56L352 102L406 40L438 98L504 73L479 128Q386 90 242 118Z')
    line('@gold','M227 134Q342 93 498 149L552 194M314 123L361 163L428 129',5)
    jewel(367,121,24); jewel(272,119,10); jewel(462,127,12)
    for(const [x,y] of [[213,52],[300,33],[414,10],[523,52]]){oval('@gold',x,y,7);star(x,y-3,8)}
    feather(522,244,.94,40,'@uniform'); feather(522,244,.7,73,'@cloth'); jewel(519,239,24)
  }
  for (const [x,y,r] of [[222,151,31],[448,136,50],[516,240,26]]) oval('@glow',x,y,r*1.6,r*.6,.65)
  end()
  // A hand raised to the star pendant.
  if(lily || queen) {
    group(queen ? 'translate(93 -16) rotate(16 365 607)' : '')
    const glove = queen ? '@uniform' : '@peach'
    const edge = queen ? ink : '9f5261'
    path(glove,'M473 808L435 704Q401 678 395 639L365 619Q349 610 344 589Q327 565 343 571L365 588L399 602L385 575L354 558Q336 545 342 538Q345 534 360 540L395 551L414 566L391 538L360 522Q341 512 346 505Q349 500 360 503L401 518L437 552L426 527L404 494Q393 477 404 476Q412 476 425 491L457 525Q474 553 486 587L491 551Q494 536 509 537L518 545Q505 553 506 593L503 639L551 718Z',edge,2.4)
    line(edge,'M391 603L414 620M411 563L437 590M436 551L449 572M486 587L478 616M417 642L433 662',1.9)
    if(lily) {
      path('fff6ec','M403 482L415 491L409 497L399 484M351 509L364 513L360 519Z')
      path('ffb6ae','M423 641L475 662L456 666L488 698L448 708L410 661Z')
    }
    line('@gold','M409 565L421 553M414 569L426 557',4)
    path(outer,'M401 698Q493 693 527 613L572 674L555 699L759 881H473L441 767L422 761Z',ink,3)
    path('@uniform','M407 700Q491 702 528 627L558 670Q505 748 424 747Z',ink,2)
    line('@gold','M402 696Q492 701 529 616M423 755Q526 747 568 668M451 759L499 852L488 773L600 871',6)
    jewel(496,703,18); end()
  }
  if (archer) {
    group('translate(574 564) rotate(-28)')
    path('@silk','M-21 -32L-103 -15L-62 49L-108 139L-37 136L0 238L37 136L108 139L62 49L103 -15L21 -32Z',ink,3)
    path('@uniform','M-72 6H72L0 216Z');line('@gold','M-83 4H83L0 218Z',4)
    for (const s of [-1,1]) feather(0,70,1.09,33*s,'@pearl')
    jewel(0,56,28); end()
  }
  star(355,510,10);star(326,552,7);star(415,568,4)
  add('</svg>')
  return sharp(Buffer.from(parts.join(''))).resize(900,880)
}

for (const name of Object.keys(palette)) {
  const base = new URL(name,output).pathname
  const image = paint(name,false)
  await image.clone().webp({quality:96,alphaQuality:98}).toFile(`${base}.webp`)
  await sharp(await image.png().toBuffer()).extract({left:160,top:65,width:390,height:390}).resize(172).webp({quality:95}).toFile(`${base}-face.webp`)
  await paint(name,true).extract({left:195,top:207,width:312,height:154}).webp({quality:96,alphaQuality:98}).toFile(`${base}-blink.webp`)

  // Match CastPortrait: 0 = neutral blink, then open/blink pairs, in row-major order.
  const width = 352, height = 240, frames = []
  for (const mood of ['', 'happy', 'surprise', 'focus', 'sad']) {
    for (const blink of mood ? [false,true] : [true]) {
      const input = await paint(name,blink,mood).extract({left:176,top:188,width,height}).png().toBuffer()
      frames.push({input,left:(frames.length%3)*width,top:Math.floor(frames.length/3)*height})
    }
  }
  await sharp({create:{width:width*3,height:height*3,channels:4,background:'#0000'}})
    .composite(frames).webp({quality:96,alphaQuality:98}).toFile(`${base}-expressions.webp`)
}
