export function createBaselines({show,field,dialog,fields,submit,cancel,view,request,history,drafts}) {
  const {node,button,group}=view;
  function showList(title) {
    show(title,"Close",async()=>{});
    submit.hidden=true;
    cancel.textContent="Close";
    if(!dialog.open)dialog.showModal();
  }
  return async function baselines(state){
    showList("Role comparison");
    const roles=[...new Set(state.grants.map(g=>g.role))].sort();
    const list=node("div",null,"policy-list");
    const message=node("p","Loading baselines…");
    fields.append(node("p","Pin a published role to compare its grants and tool controls with local policy. Pinning leaves live access unchanged."));
    if(roles.length)fields.append(group(button("Pin role",()=>pin())));
    fields.append(message,list);
    function pin(existing){
      show(existing?"Replace baseline":"Pin published role",existing?"Confirm replacement":"Pin baseline",async(data)=>{
        const result=await request("baselines","POST",{name:existing?.name??data.name,role:existing?.role??data.role,revision:state.revision,replace:existing?.version??0});
        await compare(result);return true;
      });
      if(existing)fields.append(node("strong",existing.name+" · v"+existing.version+" · "+existing.role),node("p","The previous version will remain in history. Existing exceptions do not transfer."));
      else {
        field("Baseline name","name",{hint:"reporting",pattern:"[A-Za-z0-9][A-Za-z0-9._\\-]{0,62}"});
        field("Published role","role",{items:roles});
      }
      fields.append(node("p","Pin all grants at revision "+state.revision+"."));
    }
    try{
      const items=await request("baselines");
      if(!list.isConnected)return;
      message.textContent=items.length?"Select the current version or inspect an earlier one.":"No pinned roles.";
      const seen=new Set();
      for(const item of items){
        const row=node("section");
        const actions=group(button("Compare",()=>compare(item)));
        if(!seen.has(item.name))actions.append(button("Replace",()=>pin(item)));
        row.append(node("strong",item.name+" · v"+item.version+" · "+item.role),
          node("small","Pinned by "+item.author+" at revision "+item.revision+(seen.has(item.name)?" · History":" · Current")),actions);
        list.append(row);seen.add(item.name);
      }
    }catch(error){message.textContent=error.message;}
    async function compare(item){
      showList("Compare role");
      const path="baselines/"+encodeURIComponent(item.name)+"/"+item.version;
      const list=node("div",null,"policy-list");
      const status=node("p","Comparing…");
      fields.append(status,list);
      try{
        const data=await request(path);
        if(!list.isConnected)return;
        const {baseline,differences}=data;
        status.textContent=baseline.name+" · v"+baseline.version+" · "+baseline.role.value+" · Revision "+baseline.revision+" → "+data.revision;
        const pinned=node("details");
        pinned.append(node("summary","Pinned grants · "+baseline.entries.length));
        for(const entry of baseline.entries){
          const edit=entry.point.edit;
          pinned.append(node("p",edit.summary+(edit.origin?" · Mapped from "+edit.origin:"")),node("small",controls(entry.contract)));
        }
        list.append(pinned);
        if(!differences.length)list.append(node("strong","All grants match."));
        for(const diff of differences){
          const live=diff.observed.edit;
          const row=node("section");
          row.append(node("strong",diff.kind+" · "+live.tool.qualified),node("p","Pinned · "+(diff.expected?.point.edit.summary??"No grant")),
          node("small",controls(diff.expected?.contract)),node("p","Live · "+(live.enabled?live.summary:"No grant")),node("small",controls(diff)));
          if(diff.actor)row.append(button("Revision "+diff.revision+" · "+diff.actor,()=>history(null,diff.revision)));
          else row.append(node("small","No retained author for this change."));
          list.append(row);
        }
      }catch(error){status.textContent=error.message;}
      function controls(item){
        if(item?.review==null)return "";
        return (item.review?"Approval required":"Direct calls")+" · Output "+(item.projection.join(", ")||"unrestricted");
      }
    }
  };
}
