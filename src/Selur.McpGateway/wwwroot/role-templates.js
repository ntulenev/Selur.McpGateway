import { qualified } from "./policy.js";

export function createTemplates({show,field,dialog,fields,view,request}) {
  const {node,button,group}=view;
  function choices(label,items){
    const list=node("div",null,"grant-options");
    const checks=items.map((item)=>{
      const row=node("label");
      const check=node("input");
      check.type="checkbox";
      check.checked=true;
      row.append(check,node("code",item));
      list.append(row);
      return check;
    });
    fields.append(node("strong",label),list);
    return ()=>items.filter((_,index)=>checks[index].checked);
  }
  return function templates(state){
    const sources=state.services.filter(s=>!s.importedFields).map(s=>s.source);
    const grants=state.grants.filter(g=>sources.includes(g.source));
    const roles=[...new Set(grants.map(g=>g.role))].sort();
    show("Role templates","Close",async()=>{});
    if(!dialog.open)dialog.showModal();
    const actions=group();
    fields.append(node("p","Export selected MCP grants. Review every restriction before sharing a file."),actions);
    if(!roles.length){fields.append(node("p","No MCP grants to export."));return;}
    actions.append(button("Export role",()=>{
      show("Export MCP grants","Select grants",async({sourceRole})=>{
        const tools=grants.filter(g=>g.role===sourceRole).map(qualified);
        show("Select MCP grants","Preview file",async()=>{
          const template=await request("role-templates/export","POST",{role:sourceRole,tools:selection()});
          const json=JSON.stringify(template,null,2);
          show("Review template","Download JSON",async()=>{
            const link=node("a");
            link.href=URL.createObjectURL(new Blob([json],{type:"application/json"}));
            link.download=sourceRole+"-role.json";
            link.click();setTimeout(()=>URL.revokeObjectURL(link.href),1000);
          });
          fields.append(node("strong","Allowlists may contain private values. Check this file before sharing."),node("pre",json,"template-json"));
          return true;
        });
        const selection=choices(sourceRole+" · Select up to 32 grants",tools);
        return true;
      });
      field("Source role","sourceRole",{items:roles});
    }));
  };
}
