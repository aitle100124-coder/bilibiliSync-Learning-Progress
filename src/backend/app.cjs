const readline = require('node:readline')
const fs = require('node:fs')
const qr = require('qrcode/lib/core/qrcode')

const passport = 'https://passport.bilibili.com/x/passport-login/web/qrcode/'
const api = 'https://api.bilibili.com/x/'
const home = 'https://www.bilibili.com/'
const space = 'https://space.bilibili.com/'
const ua = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/133.0.0.0 Safari/537.36'
let session = {}, key, user, courses = {}, recent = [], checked = 0
process.chdir(process.argv[2]==='--portable' ? require('node:path').dirname(__dirname) : __dirname)

function collectCookies(response) {
  for (const entry of response.headers.getSetCookie()) {
    const [name,...value] = entry.split(';')[0].split('=')
    if (['SESSDATA','DedeUserID','bili_jct','DedeUserID__ckMd5','buvid3'].includes(name))
      session[name] = value.join('=')
  }
}
async function get(path, params={}, referer=home) {
  const login = path.startsWith('https:')
  const url = new URL(login ? path : api+path)
  url.search = new URLSearchParams(params)
  const cookie = Object.entries(session).map(([k,v])=>k+'='+v).join('; ')
  const response = await fetch(url,{headers:{'User-Agent':ua,Referer:referer,Cookie:cookie},
    redirect:'manual',signal:AbortSignal.timeout(12000)})
  if(login) collectCookies(response)
  if(!response.ok) throw Error('B 站返回 HTTP '+response.status+'，请稍后重试')
  const j = await response.json()
  if(j.code === -101) throw Object.assign(Error('登录已过期，请重新扫码'),{expired:true})
  if(j.code !== 0) throw Error('B 站 '+j.code+' · '+j.message)
  return j.data
}
async function login() {
  const data = await get(passport+'poll',{qrcode_key:key})
  if(data.code) return {code:data.code}
  let url = data.url
  for(let i=0;url && !session.SESSDATA && i<5;i++){
    const target = new URL(url)
    if(target.protocol!=='https:' || !['passport.bilibili.com','passport.biligame.com','www.bilibili.com'].includes(target.hostname)) break
    const res = await fetch(target,{redirect:'manual',headers:{'User-Agent':ua},signal:AbortSignal.timeout(10000)})
    collectCookies(res)
    const next = res.headers.get('location')
    url = next && new URL(next,target).href
  }
  await identify()
  key=null
  return {code:0,ticket:JSON.stringify(session)}
}
async function identify(){
  const nav = await get('web-interface/nav')
  if(nav?.isLogin===false) throw Object.assign(Error('请重新扫码'),{expired:true})
  if(!nav?.isLogin || !Number.isSafeInteger(nav.mid)) throw Error('无法验证登录状态')
  const file = 'data/'+nav.mid+'.json'
  courses = fs.existsSync(file) ? JSON.parse(fs.readFileSync(file)) : {}
  user = {name:nav.uname,mid:nav.mid}
}
function save(snapshot=courses){
  fs.mkdirSync('data',{recursive:true})
  const file = 'data/'+user.mid+'.json'
  fs.writeFileSync(file+'.tmp', JSON.stringify(snapshot))
  fs.renameSync(file+'.tmp',file)
}
let artwork = {}
async function updateArtwork(row){
  if(!row?.cover || artwork.url===row.cover) return
  artwork={url:row.cover}
  try{
    const url=new URL(row.cover,home)
    if(!/^i\d+\.hdslb\.com$/.test(url.hostname)) return
    url.protocol='https:'
    url.pathname+='@336w_192h_1c.jpg'
    const response=await fetch(url,{headers:{Referer:home},redirect:'error',signal:AbortSignal.timeout(3000)})
    if(response.ok && response.headers.get('content-type')?.startsWith('image/')){
      artwork.image=Buffer.from(await response.arrayBuffer()).toString('base64')
    }
  }catch{ /* The phone record remains usable without artwork. */ }
}
function historyItem(row){
  const h = row.history
  return {bv:h.bvid,cid:h.cid,p:h.page,title:row.title,part:h.part,at:row.view_at,
    sec:row.progress,dt:h.dt,duration:row.duration,cover:row.cover}
}
async function sync(deep){
  const rows = []
  let cursor = {}
  for(let i=0;i<(deep?10:1);i++){
    const data = await get('web-interface/history/cursor',{...cursor,ps:30,type:'archive'})
    rows.push(...data.list.filter(x=>x.history?.bvid).map(historyItem))
    if(!data.list.length || !data.cursor?.view_at || data.cursor.view_at===cursor.view_at) break
    const {max,business,view_at} = data.cursor
    cursor = {max,business,view_at}
  }
  recent = rows.slice(0,30)
  await updateArtwork(recent.find(phone))
  checked = Date.now()
  for(const course of Object.values(courses)){
    if(course.removed || !course.active) continue
    const byId = new Map(course.items.map(x=>[course.multi?x.cid:x.bv,x]))
    for(const row of rows){
      const item = byId.get(course.multi?row.cid:row.bv)
      if(!item || item.bv!==row.bv || item.at>row.at) continue
      item.at = row.at
      item.sec = row.sec
      item.done ||= row.sec===-1 || row.sec>=item.duration && item.duration>0
      if(!course.last || course.last.at<=row.at) course.last=row
    }
    const last = course.last
    if(last?.cid && course.chapterId!==last.cid){
      try {
        const info = await get('player/wbi/v2',{bvid:last.bv,cid:last.cid})
        course.points = (info.view_points||[]).map(({content,from,to})=>({content,from,to}))
        course.chapterId=last.cid
      } catch {course.points=[]}
    }
  }
  if(Object.keys(courses).length) save()
}
async function loadCourse(input, singleVideo=false){
  const bv = input.match(/BV[a-zA-Z0-9]{10}/)?.[0]
  let [,mid,id] = input.match(/(\d+)\/lists\/(\d+)/)||[]
  if(bv){
    const video = await get('web-interface/view',{bvid:bv})
    if(singleVideo || !video.ugc_season || video.pages.length>1){
      if(!video.pages?.length)throw Error('该视频暂时无法读取')
      return {id:bv,title:video.title,multi:true,items:video.pages.map(p=>({
        bv,cid:p.cid,title:p.part,duration:p.duration,p:p.page}))}
    }
    mid=video.owner.mid
    id=video.ugc_season.id
  }
  if(!mid || !id) throw Error('请输入 BV 号、视频地址或 UP 主空间的合集链接')
  const items=[]
  let title
  for(let page=1;;page++){
    const data = await get('polymer/web-space/seasons_archives_list',
      {mid,season_id:id,page_num:page,page_size:30,sort_reverse:false},space+mid+'/')
    title=data.meta.name
    for(const a of data.archives){
      const item={bv:a.bvid,title:a.title,duration:a.duration}
      if(a.playback_position===-1 || a.playback_position===100) item.done=true
      else if(a.playback_position>0) item.sec=Math.floor(a.duration*a.playback_position/100)
      items.push(item)
    }
    if(items.length>=data.page.total || !data.archives.length) break
  }
  if(!items.length) throw Error('合集为空或暂时不可访问')
  return {id:'s'+id,title,items}
}
function state(){
  return {user,courses,recent,checked}
}

// Keep the remote catalogue in memory only. One UI request reads at most four
// resource pages, with a separate cursor for the user's subscribed collections.
let favorites
function addVideo(row, missing=false){
  const bv=row.bvid||row.bv_id
  if(row.type!==2 || !/^BV[a-zA-Z0-9]{10}$/.test(bv))return
  const unavailable=missing || !row.title || row.title==='已失效视频' || !!(row.attr & 1)
  const previous=favorites.items.get(bv)
  if(previous && (!previous.unavailable || unavailable))return
  const title=unavailable?(missing?'暂无视频详情':'已失效视频')+' · '+bv:row.title
  favorites.items.set(bv,{id:bv,input:bv,title,unavailable})
}
async function favoritePage(first){
  const referer=space+user.mid+'/favlist'
  if(first || !favorites){
    favorites={items:new Map(),folders:[],collectionPage:1,warnings:new Set()}
    try{
      const data=await get('v3/fav/folder/created/list-all',{up_mid:user.mid},referer)
      favorites.folders=(data?.list||[]).filter(f=>f.media_count!==0).map(f=>({
        id:f.id,total:f.media_count,pn:1,seen:new Set()
      }))
    }catch(e){
      if(e.expired)throw e
      favorites.warnings.add('收藏夹读取失败：'+e.message)
    }
  }
  const {items,folders,warnings}=favorites
  if(favorites.collectionPage){
    try{
      const data=await get('v3/fav/folder/collected/list',
        {up_mid:user.mid,pn:favorites.collectionPage,ps:30,platform:'web'},space+user.mid+'/')
      for(const x of data?.list||[]){
        if(x.type!==21)continue
        const id='s'+x.id
        items.set(id,{title:x.title,id,input:(x.upper?.mid||x.mid)+'/lists/'+x.id})
      }
      favorites.collectionPage=data?.has_more && data.list?.length?favorites.collectionPage+1:0
    }catch(e){
      if(e.expired)throw e
      warnings.add('合集读取失败：'+e.message)
      favorites.collectionPage=0
    }
  }
  for(let n=0;n<4 && folders.length;n++){
    const folder=folders[0]
    try{
      const data=await get('v3/fav/resource/list',
        {media_id:folder.id,pn:folder.pn,ps:20,order:'mtime',type:0,tid:0,platform:'web'},referer)
      const before=folder.seen.size
      for(const row of data?.medias||[]){
        folder.seen.add(row.type+':'+row.id)
        addVideo(row)
      }
      if(data?.has_more && folder.seen.size>before){
        folder.pn++
        continue
      }
      // A page can be short even when has_more is true. The index also
      // contains unavailable videos omitted entirely from the detail pages.
      if(folder.seen.size<(data?.info?.media_count??folder.total) || data?.has_more){
        const index=await get('v3/fav/resource/ids',{media_id:folder.id},referer)
        if(!Array.isArray(index))throw Error('收藏索引不可用')
        for(const row of index){
          if(!folder.seen.has(row.type+':'+row.id))addVideo(row,true)
        }
      }
    }catch(e){
      if(e.expired)throw e
      warnings.add('部分收藏未加载：'+e.message)
    }
    folders.shift()
  }
  return {list:[...items.values()].sort((a,b)=>Number(!!a.unavailable)-Number(!!b.unavailable)),
    more:!!(folders.length || favorites.collectionPage),warning:[...warnings].join('  ')}
}
async function action(path,body){
  if(path==='/clear-artwork'){artwork={};return {}}
  if(path==='/state') return state()
  if(path==='/logout'){
    session={}; user=null; courses={}; recent=[]; checked=0; key=null; artwork={}; favorites=null
    return {code:0}
  }
  if(!user){
    if(path==='/restore'){
      session=JSON.parse(body.ticket)
      try{
        await identify()
        return state()
      }catch(error){
        session={}
        if(error.expired) return {expired:true}
        throw error
      }
    }
    if(path==='/qr'){
      session={}
      const data=await get(passport+'generate')
      key=data.qrcode_key
      const matrix=qr.create(data.url).modules
      return {size:matrix.size,bits:Array.from(matrix.data)}
    }
    if(path==='/poll' && key) return login()
    throw Error('请重新扫码登录')
  }
  if(path==='/favorites')return favoritePage(body.page===1)
  if(path==='/add'){
    const course=await loadCourse(body.input,body.singleVideo===true)
    const old=courses[course.id]
    if(old?.items){
      const previous=new Map(old.items.map(x=>[x.cid||x.bv,x]))
      course.last=old.last
      course.items=course.items.map(x=>({...previous.get(x.cid||x.bv),...x}))
    }
    course.active=true
    courses[course.id]=course
    save()
  }
  if(path==='/remove' || path==='/recover' || path==='/purge'){
    const id=body.id
    if(typeof id!=='string' || !/^(s\d+|BV[a-zA-Z0-9]{10})$/.test(id)) throw Error('课程编号无效')
    const old=courses[id]
    const next={...courses}
    if(path==='/purge'){
      if(!old?.removed) throw Error('只能彻底删除已移除的课程')
      // Forget local details without re-adding a remote favorite on refresh.
      if(id.startsWith('s') || old.favorite || favorites?.items.has(id)) next[id]={dismissed:true}
      else delete next[id]
    }else if(path==='/remove'){
      if(old?.dismissed) throw Error('该课程已删除')
      const favorite=favorites?.items.get(id)
      if(!old && !favorite && (!id.startsWith('s') || !body.title)) throw Error('找不到课程')
      next[id]={...(old||{id,title:favorite?.title||body.title}),removed:true,favorite:!!favorite}
    }else if(old?.removed){
      if(old.items) next[id]={...old,removed:false}
      else delete next[id]
    }
    save(next)
    courses=next
  }
  if(path==='/toggle' && Object.hasOwn(courses,body.id) && !courses[body.id].removed && !courses[body.id].dismissed){
    courses[body.id].active=body.active
    save()
  }
  if(path==='/sync') await sync(body.deep)
  return state()
}

function position(seconds){
  if(seconds===-1) return '已看完'
  if(seconds==null) return '进度未知'
  return Math.floor(seconds/60)+':'+String(seconds%60).padStart(2,'0')
}
function phone(row){ return [1,3,5,7].includes(row.dt) }
function localTime(ms){ return new Date(ms).toLocaleString('zh-CN',{hour12:false}) }

function courseView(course){
  const {id,title,active,items,last}=course
  if(!active) return {id,title,active}
  const current=last?items.findIndex(x=>course.multi?x.cid===last.cid:x.bv===last.bv):-1
  const remaining=items.filter(x=>!x.done)
  const seconds=remaining.reduce((sum,x)=>sum+Math.max(0,x.duration-(x.sec||0)),0)
  const unknown=remaining.filter(x=>x.sec==null).length
  const chapter=course.points?.find(x=>x.from<=last?.sec && last.sec<x.to)
  const detail=current<0?'尚无匹配的观看记录':[
    '第 '+(current+1)+' 集',items[current].title,
    chapter?.content || (last.part!==items[current].title?last.part:''),
    position(last.sec)
  ].filter(Boolean).join('  ·  ')
  const duration=items.reduce((sum,x)=>sum+x.duration,0)
  return {id,title,active,current,detail,duration,seconds,unknown,at:last?.at||0,
    total:items.length,done:items.length-remaining.length,
    summary:'剩 '+remaining.length+' 集    约 '+Math.ceil(seconds/60)+' 分钟',
    estimate:unknown?unknown+' 集进度未知，按全长估算':'',
    rows:items.map((x,i)=>({
      name:(i===current?'▶  ':'')+(i+1)+'    '+x.title,
      time:(x.done?'已完成':position(x.sec))+'  /  '+position(x.duration),
      link:'https://www.bilibili.com/video/'+encodeURIComponent(x.bv)+'/?p='+(x.p||1)+'&t='+Math.max(0,x.sec||0)
    }))}
}
function desktop(data){
  if(!data.user) return data
  const mobile=data.recent.find(phone)
  return {name:data.user.name,mid:data.user.mid,checked:data.checked?localTime(data.checked):'等待同步',
    mobile:mobile?mobile.title:'最近 30 条记录中暂无手机播放',
    image:mobile?artwork.image:null,
    played:mobile?localTime(mobile.at*1000)+'    ·    P'+mobile.p+'    '+position(mobile.sec):'',
    removed:Object.values(data.courses).filter(c=>c.removed).map(({id,title})=>({id,title})),
    dismissed:Object.keys(data.courses).filter(id=>data.courses[id].dismissed),
    courses:Object.values(data.courses).filter(c=>!c.removed && !c.dismissed).map(courseView),
    recent:data.recent.map(x=>({input:x.bv,title:(phone(x)?'手机':'其他')+'    P'+x.p+'    '+position(x.sec)+'    '+x.title}))}
}
async function run(){
  const input=readline.createInterface({input:process.stdin})
  for await(const line of input){
    try{
      const request=JSON.parse(Buffer.from(line,'base64').toString('utf8'))
      const data=await action(request.path,request)
      console.log(JSON.stringify(desktop(data)))
    }catch(e){console.log(JSON.stringify({error:e.message,expired:e.expired}))}
  }
}
if(require.main===module) run()
module.exports={loadCourse,get,action,desktop}

