export function createProposals(workspace){
 const {show,dialog,field,fields,cancel,submit,view,request,drafts}=workspace;
 const {node,button,group}=view;
 return async function proposals(state){
  show("Saved proposals","Close",async()=>{});
  submit.hidden=true;cancel.textContent="Close";
  const list=node("div",null,"policy-list");
  fields.append(node("p","Private proposals expire 30 days after their last edit."),list);
  if(!dialog.open)dialog.showModal();
  list.textContent="Loading…";
  try{
   const items=await request("proposals");
   if(!list.isConnected)return;
   list.textContent=items.length?"":"No saved proposals.";
   for(const item of items){
    const path="proposals/"+item.id+"/"+item.version;
    const row=node("details");
    row.append(node("summary",item.title+" · v"+item.version),node("small",item.plan.source+" · Revision "+item.plan.revision+" · "+new Date(item.updated).toLocaleString()));
    for(const edit of item.plan.edits)row.append(node("p",edit.summary));
    const actions=group();
    actions.append(button("Rename",()=>{
     show("Rename proposal","Rename",async data=>{await request(path+"/rename","POST",data);await proposals(state);return true});
     field("Proposal name","title",{value:item.title}).maxLength=80;
    }),button("Discard",()=>{
     show("Discard proposal","Discard",async()=>{await request(path,"DELETE");await proposals(state);return true},true);
     fields.append(node("p",item.title+" · This proposal will be deleted."));
    },"link danger"));
    row.append(actions);list.append(row);
   }
  }catch(e){list.textContent=e.message}
 }
}
