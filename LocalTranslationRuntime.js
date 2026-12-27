/* Exact local dictionary provider; rendering belongs to EnglishRuntime's shared adapters. */
(function(g){
 'use strict';var cfg=g.CelesphoniaLocalConfig;if(!cfg||!g.require)return;
 var fs=require('fs'),path=require('path'),Decoder=require('string_decoder').StringDecoder,own=Object.prototype.hasOwnProperty;
 function read(file){try{return JSON.parse(fs.readFileSync(file,'utf8').replace(/^\ufeff/,''));}catch(e){if(e.code!=='ENOENT')g.CelesphoniaLocalError=String(e.message||e);return null;}}
 var binding=read(cfg.binding),run=null,options=null,overrides={},legacy={},rows=Object.create(null),dictionary=Object.create(null),targets=Object.create(null),colors=Object.create(null),position=0,carry='',decoder=new Decoder('utf8'),loading=false,revision=0,covered=read(cfg.covered)||{};
 var labels={},descriptions={},humanLabels={},enemyPrefixes={},enemyNames={},maps={Display:dictionary,Labels:labels,Descriptions:descriptions,HumanLabels:humanLabels,EnemyPrefixes:enemyPrefixes,EnemyNames:enemyNames};
 g.CelesphoniaLocalMode=!!(binding&&binding.Enabled);if(!g.CelesphoniaLocalMode)return;
 function file(name){return path.join(cfg.home,'Runs',run.Id,name);}
 function scope(){return options&&options.Scope||run&&run.Scope||[];}
 var baseFields={},extraFields={},renderLayer='effective',layerGeneration='',layerLoading=false;
  // Match LocalLibrary.Valid before displaying any journal or authored row.
  function controls(){return /(?:\\|\x1b)(?:[A-Za-z]+(?:\[[^\]\r\n]*\]|<[^>\r\n]*>)?|[.$|!><^{}\\])|%[1-9]|<(?:\/?[A-Za-z][^>\r\n]*)>|(?:if|en|cmpd|cmxs)\([^\r\n]*\)/g;}
  function valid(source,target){
   if(typeof source!=='string'||typeof target!=='string'||!source.trim()||!target.trim()||source.length>12000||target.length>24000)return false;
   function lines(s){return (s.match(/\n/g)||[]).length;}
   function codes(s){return s.match(controls())||[];}
   function parts(s){var c=codes(s),format=function(x){return /^%[1-9]$/.test(x);};return [c.filter(function(x){return !format(x);}),c.filter(format).sort()];}
   function numbers(s){return (s.replace(controls(),'').replace(/\b\d{1,3}(?:,\d{3})+\b/g,function(x){return x.replace(/,/g,'');}).match(/[+-]?\d+(?:\.\d+)?/g)||[]);}
   return lines(source)===lines(target)&&JSON.stringify(parts(source))===JSON.stringify(parts(target))&&JSON.stringify(numbers(source))===JSON.stringify(numbers(target));
  }
 function allowed(kind,source){return scope().indexOf(kind)>=0||options&&(options.IncludeSources||[]).indexOf(source)>=0;}
 function assignLayers(value){if(!value||value.format!==2)return;baseFields=value.baseFields||{};extraFields=value.fields||{};renderLayer=value.layer||'effective';if(value.covered)covered=value.covered;}
 function readLayers(){if(!run||layerLoading)return;var meta=read(file('layers-meta.json'));if(!meta||meta.generation===layerGeneration)return;layerLoading=true;var id=run.Id;fs.readFile(file('layers.json'),'utf8',function(error,text){layerLoading=false;if(error){g.CelesphoniaLocalError=String(error);return;}if(!run||run.Id!==id)return;try{assignLayers(JSON.parse(text));layerGeneration=meta.generation;rebuild();}catch(e){g.CelesphoniaLocalError=String(e);}});}
 function rebuild(){
  Object.keys(maps).forEach(function(name){Object.keys(maps[name]).forEach(function(key){delete maps[name][key];});});targets=Object.create(null);var ambiguous=Object.create(null),selected=scope();
  function merge(fields){if(!fields)return;Object.keys(maps).forEach(function(name){Object.keys(fields[name]||{}).forEach(function(key){maps[name][key]=fields[name][key];if(name==='Display')targets[fields[name][key]]=true;});});}
  merge(baseFields);
   if(renderLayer==='effective'||renderLayer==='model')Object.keys(rows).forEach(function(key){var row=rows[key],edit=overrides[key],kind=covered[row.Source];if(!kind||row.Category!==kind||!allowed(kind,row.Source))return;if(edit&&(edit.Source!==row.Source||edit.Category!==kind))edit=null;if(edit&&(edit.LeaveOriginal||edit.Deferred))return;var target=renderLayer==='effective'&&edit&&valid(row.Source,edit.Target)?edit.Target:row.Target;
    merge(renderLayer==='effective'&&edit&&valid(row.Source,edit.Target)&&edit.Fields||legacy[key]||row.Fields);dictionary[row.Source]=renderLayer==='model'?row.Target:target;targets[target]=true;
  });
   if(renderLayer==='effective'||renderLayer==='user')Object.keys(overrides).forEach(function(key){var row=overrides[key];if(covered[row.Source]&&covered[row.Source]===row.Category&&valid(row.Source,row.Target)&&!row.LeaveOriginal&&!row.Deferred&&allowed(covered[row.Source],row.Source)){merge(row.Fields);dictionary[row.Source]=row.Target;targets[row.Target]=true;}});merge(extraFields);revision++;
 }
 function install(id){if(!/^[a-f0-9]{32}$/.test(id||'')){run=null;return;}run=read(path.join(cfg.home,'Runs',id,'run.json'));if(!run||run.GameKey!==cfg.gameKey){run=null;return;}rows=Object.create(null);position=0;carry='';decoder=new Decoder('utf8');options=read(file('options.json'));overrides=read(file('overrides.json'))||{};legacy=read(file('legacy-fields.json'))||{};colors=read(file('technical-colors.json'))||Object.create(null);baseFields={};extraFields={};assignLayers(read(file('layers.json')));rebuild();}
 install(binding.RunId);
 function tail(){if(!run||loading)return;var size;try{size=fs.statSync(file('results.jsonl')).size;}catch(e){if(e.code!=='ENOENT')g.CelesphoniaLocalError=String(e);return;}if(size<position){install(run.Id);return;}if(size===position)return;loading=true;var id=run.Id,at=position;
  fs.open(file('results.jsonl'),'r',function(error,fd){if(error){loading=false;return;}var buffer=new Buffer(Math.min(65536,size-at));fs.read(fd,buffer,0,buffer.length,at,function(err,n){fs.close(fd,function(){});loading=false;if(err||!run||run.Id!==id)return;position+=n;carry+=decoder.write(buffer.slice(0,n));var lines=carry.split('\n');carry=lines.pop();lines.forEach(function(line){if(!line.trim())return;try{var row=JSON.parse(line.replace(/^\ufeff/,''));if(row.Source&&typeof row.Target==='string'){if(/^(?:black|white|red|green|blue|transparent|#[0-9a-f]{3,8})$/i.test(row.Source))colors[row.Target]=row.Source;if(covered[row.Source]&&covered[row.Source]===row.Category&&typeof row.Key==='string'&&valid(row.Source,row.Target))rows[row.Key]=row;}}catch(e){g.CelesphoniaLocalError='Invalid cache record: '+e.message;}});rebuild();if(position<size)setTimeout(tail,0);});});
 }
 function translate(text,kind){if(typeof text!=='string'||!run||!binding.Enabled)return text;var raw=text.replace(/\x1b/g,'\\'),category=covered[raw]||covered[text];if(category&&!allowed(category,raw))return text;if(targets[text])return text;var target=dictionary[raw];if(target===undefined)target=dictionary[text];if(target===undefined&&raw.indexOf('\n')>=0)target=raw.split('\n').map(function(line){return own.call(dictionary,line)?dictionary[line]:line;}).join('\n');return target===undefined?text:text.indexOf('\x1b')>=0?target.replace(/\\/g,'\x1b'):target;}
 var stamp='';function refresh(){var next=read(cfg.binding);if(!next)return;if(!binding||next.RunId!==binding.RunId){binding=next;install(binding.RunId);}else binding=next;if(!run)return;var settings=read(file('options.json')),edits=read(file('overrides.json'))||{},s=JSON.stringify([binding.Enabled,settings,edits]);if(s!==stamp){stamp=s;options=settings;overrides=edits;rebuild();}readLayers();tail();}
 g.CelesphoniaLocalProvider={dictionary:dictionary,labels:labels,descriptions:descriptions,humanLabels:humanLabels,enemyPrefixes:enemyPrefixes,enemyNames:enemyNames,translate:translate,observe:function(text){return text;},revision:function(){return revision;},recoverColor:function(text){return colors[text]||text;}};
 g.CelesphoniaLocalTranslation={translate:translate,flush:function(){},reload:refresh,status:function(){return {enabled:!!(binding&&binding.Enabled),run:run&&run.Id,language:run&&run.Language,entries:Object.keys(rows).length,error:g.CelesphoniaLocalError||null,renderer:'shared-covered-dictionary'};}};
 tail();setInterval(tail,500);setInterval(refresh,1200);
})(window);
