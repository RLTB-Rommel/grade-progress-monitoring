export async function downloadFile(name, streamRef, mime) {
    const buffer = await streamRef.arrayBuffer();
    const url = URL.createObjectURL(new Blob([buffer], {type:mime}));
    try {
        const link=document.createElement("a");
        link.href=url; link.download=name; document.body.appendChild(link); link.click(); link.remove();
    } finally { setTimeout(()=>URL.revokeObjectURL(url), 1000); }
}
export async function downloadWord(name, streamRef) {
    return downloadFile(name,streamRef,"application/vnd.openxmlformats-officedocument.wordprocessingml.document");
}
