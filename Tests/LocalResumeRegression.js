// Isolated live-provider checks. Optionally pass a compiled launcher EXE to
// exercise the actual C# resume decision against the same scenarios.
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const vm = require('vm');
const os = require('os');
const cp = require('child_process');
const id = 'a'.repeat(32), home = 'fixture', dir = path.join(home, 'Runs', id);
const files = new Map();
const put = (name, value) => files.set(name, typeof value === 'string' ? value : JSON.stringify(value));
const get = name => { if (!files.has(name)) { const e = Error('missing'); e.code = 'ENOENT'; throw e; } return files.get(name); };
const runfile = name => path.join(dir, name);
const append = row => put(runfile('results.jsonl'), (files.get(runfile('results.jsonl')) || '') + JSON.stringify(row) + '\n');
const fakeFs = {
  readFileSync: get,
  statSync: name => ({size: Buffer.byteLength(get(name))}),
  open: (name, mode, cb) => cb(null, name),
  read: (name, buffer, offset, length, position, cb) => {
    const bytes = Buffer.from(get(name)), n = bytes.copy(buffer, offset, position, position + length);
    cb(null, n);
  },
  close: (fd, cb) => cb(),
  readFile: (name, encoding, cb) => { try { cb(null, get(name)); } catch (e) { cb(e); } }
};
const covered = {'Gain 100 HP':'Dialogue', '\\C[2]Hello':'Dialogue', '%1 meets %2':'Dialogue',
  'First\nSecond':'Dialogue', 'Other':'Names', 'Authored':'Dialogue', 'Deferred':'Dialogue'};
const binding = path.join(home, 'binding.json'), coverfile = path.join(home, 'covered.json');
put(binding, {Enabled:true, RunId:id});
put(coverfile, covered);
put(runfile('run.json'), {Id:id, GameKey:'game', Scope:['Dialogue']});
put(runfile('options.json'), {Scope:['Dialogue'], RenderLayer:'effective'});
put(runfile('overrides.json'), {
  authored:{Key:'authored', Source:'Authored', Category:'Dialogue', Target:'Texte humain'},
  deferred:{Key:'deferred', Source:'Deferred', Category:'Dialogue', Deferred:true}
});
const row = (Key, Source, Target, Category='Dialogue') => ({Key, Source, Target, Category});
append(row('number', 'Gain 100 HP', 'Gagne 200 PV'));
append(row('control', '\\C[2]Hello', '\\C[3]Salut'));
append(row('lines', 'First\nSecond', 'Premier deuxième'));
append(row('format', '%1 meets %2', '%2 rencontre %1'));
append(row('outside', 'Other', 'Autre', 'Names'));
append(row('authored', 'Authored', 'Modèle'));
append(row('deferred', 'Deferred', 'Modèle'));
append(row('color', 'black', 'noir'));
const timers = [];
const context = {Buffer, setTimeout:()=>{}, setInterval:f=>timers.push(f),
  require:name=>name==='fs'?fakeFs:require(name),
  CelesphoniaLocalConfig:{home, binding, covered:coverfile, gameKey:'game'}};
context.window = context;
vm.createContext(context);
vm.runInContext(fs.readFileSync(path.join(__dirname, '..', 'LocalTranslationRuntime.js'), 'utf8'), context);
const provider = context.CelesphoniaLocalProvider;
assert.strictEqual(provider.translate('Gain 100 HP'), 'Gain 100 HP');
assert.strictEqual(provider.translate('\\C[2]Hello'), '\\C[2]Hello');
assert.strictEqual(provider.translate('First\nSecond'), 'First\nSecond');
assert.strictEqual(provider.translate('%1 meets %2'), '%2 rencontre %1');
assert.strictEqual(provider.translate('Other'), 'Other');
assert.strictEqual(provider.translate('Authored'), 'Texte humain');
assert.strictEqual(provider.translate('Deferred'), 'Deferred');
assert.strictEqual(provider.recoverColor('noir'), 'black');
append(row('number', 'Gain 100 HP', 'Gagne 100 PV'));
append(row('control', '\\C[2]Hello', '\\C[2]Salut'));
append(row('lines', 'First\nSecond', 'Premier\nDeuxième'));
append(row('number', 'Gain 100 HP', 'Gagne 999 PV'));
timers.forEach(f=>f());
assert.strictEqual(provider.translate('Gain 100 HP'), 'Gagne 100 PV');
assert.strictEqual(provider.translate('\\C[2]Hello'), '\\C[2]Salut');
assert.strictEqual(provider.translate('First\nSecond'), 'Premier\nDeuxième');
assert.strictEqual(context.CelesphoniaLocalTranslation.status().error, null);
console.log('PASS: live journal validation, scope, overrides, framing and color recovery');

if (process.argv[2]) {
  const launcher = path.resolve(process.argv[2]);
  const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'celesphonia-resume-'));
  try {
    const source = path.join(temp, 'Resume.cs'), exe = path.join(temp, 'Resume.exe');
    fs.writeFileSync(source, [
      'using System;',
      'class Proof { static void Check(bool ok){if(!ok)throw new Exception("Resume decision failed");}',
      'static void Main(){',
      'var unit=new LocalUnit{Source="Gain 100 HP",Category="Dialogue"};',
      'var bad=new LocalResult{Source=unit.Source,Category=unit.Category,Target="Gain 200 HP",Generation=5};',
      'var good=new LocalResult{Source=unit.Source,Category=unit.Category,Target="Gain 100 PV",Generation=5};',
      'var edit=new LocalEdit{Source=unit.Source,Category=unit.Category,Target="Gain 100 PV"};bool forced;',
      'Check(LocalTranslationWorker.ResumeDecision(unit,bad,null,false,false,0,out forced)=="pending");',
      'Check(LocalTranslationWorker.ResumeDecision(unit,good,null,false,false,0,out forced)=="done");',
      'Check(LocalTranslationWorker.ResumeDecision(unit,good,null,false,true,6,out forced)=="pending"&&forced);',
      'Check(LocalTranslationWorker.ResumeDecision(unit,good,null,false,true,5,out forced)=="done");',
      'Check(LocalTranslationWorker.ResumeDecision(unit,bad,edit,false,true,6,out forced)=="retained");',
      'Check(LocalTranslationWorker.ResumeDecision(unit,bad,null,true,true,6,out forced)=="retained");',
      'edit.Deferred=true;Check(LocalTranslationWorker.ResumeDecision(unit,bad,edit,false,true,6,out forced)=="deferred");',
      'bad.Source="Other";Check(LocalTranslationWorker.ResumeDecision(unit,bad,null,false,false,0,out forced)=="pending");',
      'Console.WriteLine("PASS: C# resume and protected regeneration");}}'
    ].join('\n'));
    const compiler = path.join(process.env.WINDIR, 'Microsoft.NET', 'Framework64', 'v4.0.30319', 'csc.exe');
    cp.execFileSync(compiler, ['/nologo', '/target:exe', '/reference:'+launcher, '/out:'+exe, source], {stdio:'inherit'});
    fs.copyFileSync(launcher, path.join(temp, path.basename(launcher)));
    cp.execFileSync(exe, [], {stdio:'inherit'});
  } finally { fs.rmSync(temp, {recursive:true, force:true}); }
}
